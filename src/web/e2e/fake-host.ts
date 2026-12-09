import type { Page, Route } from "@playwright/test";

// A fake host for the production build that `vite preview` serves: the session and the
// inventory's API, in memory, with the rules the real host enforces that the screens rely on,
// versions included: a change names the version it was made from in If-Match, answers 428
// without one and 412 when another change came first.

interface Database {
  id: string;
  name: string;
  engine: string;
  environment: string;
  hosting: string;
  host: string;
  port: number;
  catalog: string;
  connectionSecret: string | null;
  owners: { users: string[]; groups: string[] };
  profiles: string[];
  retiredAt: string | null;
  version: string;
}

interface Environment {
  name: string;
  kind: string;
  version: string;
}

export interface FakeHost {
  databases: Database[];
  environments: Environment[];
  requests: {
    method: string;
    path: string;
    body: unknown;
    csrf: string | null;
    ifMatch: string | null;
  }[];
  /** The version the next change gets, as PostgreSQL's xmin would: a test plays another
   * administrator by changing a resource and giving it this version. */
  nextVersion: () => string;
}

interface SessionUser {
  subject: string;
  name: string;
  roles: string[];
  groups: string[];
}

export const administrator: SessionUser = {
  subject: "alice",
  name: "Alice Admin",
  roles: ["grant-inventory-admin"],
  groups: [],
};
export const reader: SessionUser = {
  subject: "bob",
  name: "Bob Reader",
  roles: [],
  groups: ["sales-dba"],
};

export async function fakeHost(
  page: Page,
  user: SessionUser | null,
): Promise<FakeHost> {
  let xmin = 730;
  const nextVersion = () => String(++xmin);
  const host: FakeHost = {
    databases: [
      {
        id: "0194f0c2-6b3a-7c1e-9a2f-3d4b5c6d7e8f",
        name: "Sales (production)",
        engine: "postgresql",
        environment: "production",
        hosting: "self-managed",
        host: "sales-db.internal.example",
        port: 5432,
        catalog: "sales",
        connectionSecret: "sales-production",
        owners: { users: ["carol"], groups: ["sales-dba"] },
        profiles: ["read", "write"],
        retiredAt: null,
        version: nextVersion(),
      },
    ],
    environments: [
      { name: "production", kind: "production", version: nextVersion() },
      { name: "staging", kind: "non-production", version: nextVersion() },
    ],
    requests: [],
    nextVersion,
  };
  const isAdministrator =
    user?.roles.includes("grant-inventory-admin") ?? false;
  const kindOf = (environment: string) =>
    host.environments.find((item) => item.name === environment)?.kind ??
    "production";
  const details = (database: Database) => ({
    ...database,
    environmentKind: kindOf(database.environment),
    createdBy: "alice",
    createdAt: "2026-11-30T09:00:00Z",
    modifiedBy: "alice",
    modifiedAt: "2026-11-30T09:00:00Z",
  });
  const json = (
    route: Route,
    status: number,
    body?: unknown,
    version?: string,
  ) =>
    route.fulfill({
      status,
      contentType:
        status >= 400 ? "application/problem+json" : "application/json",
      ...(version === undefined ? {} : { headers: { ETag: `"${version}"` } }),
      ...(body === undefined ? {} : { body: JSON.stringify(body) }),
    });
  const versionRequired = {
    status: 428,
    title: "Version required",
    detail:
      "A change names the version it was made from: read the resource, then send its version in 'If-Match: \"<version>\"'.",
  };
  const versionStale = {
    status: 412,
    title: "Version out of date",
    detail:
      "Someone else changed the resource since this version was read; nothing was changed. Read it again, then retry.",
  };

  await page.route("**/bff/user", (route) =>
    user === null ? json(route, 401) : json(route, 200, user),
  );

  await page.route("**/api/inventory/**", async (route) => {
    const request = route.request();
    const url = new URL(request.url());
    const method = request.method();
    const body: unknown =
      request.postData() === null ? undefined : request.postDataJSON();
    const ifMatch = await request.headerValue("If-Match");
    host.requests.push({
      method,
      path: url.pathname,
      body,
      csrf: await request.headerValue("X-CSRF"),
      ifMatch,
    });
    // One strong entity tag; anything else (none, *, a weak tag, a list) names no version.
    const named = /^"(0|[1-9][0-9]*)"$/.exec(ifMatch?.trim() ?? "")?.[1];
    const precondition = (route: Route, current: string) =>
      named === undefined
        ? json(route, 428, versionRequired)
        : named === current
          ? undefined
          : json(route, 412, versionStale);

    if (method !== "GET" && !isAdministrator) {
      return json(route, 403);
    }
    if (url.pathname === "/api/inventory/environments") {
      return json(route, 200, host.environments);
    }
    const environmentName = /^\/api\/inventory\/environments\/([^/]+)$/.exec(
      url.pathname,
    )?.[1];
    if (environmentName !== undefined && method === "PUT") {
      const { kind } = body as { kind: string };
      const environment = host.environments.find(
        (item) => item.name === environmentName,
      );
      if (environment === undefined) {
        if (named !== undefined) {
          return json(route, 412, versionStale);
        }
        const defined = { name: environmentName, kind, version: nextVersion() };
        host.environments.push(defined);
        return json(route, 201, defined, defined.version);
      }
      const failed = precondition(route, environment.version);
      if (failed !== undefined) {
        return failed;
      }
      environment.kind = kind;
      environment.version = nextVersion();
      return json(route, 200, environment, environment.version);
    }
    if (url.pathname === "/api/inventory/databases" && method === "GET") {
      const retired = url.searchParams.get("status") === "retired";
      return json(
        route,
        200,
        host.databases
          .filter((database) => (database.retiredAt !== null) === retired)
          .filter(
            (database) =>
              isAdministrator ||
              database.owners.users.length + database.owners.groups.length > 0,
          )
          .map(details),
      );
    }
    if (url.pathname === "/api/inventory/databases" && method === "POST") {
      const registration = body as Omit<
        Database,
        "id" | "retiredAt" | "version"
      >;
      const id = `0194f0c2-6b3a-7c1e-9a2f-${String(host.databases.length).padStart(12, "0")}`;
      host.databases.push({
        ...registration,
        id,
        retiredAt: null,
        version: nextVersion(),
      });
      return json(route, 201, { id });
    }

    const match = /^\/api\/inventory\/databases\/([^/]+)(\/[a-z-]+)?$/.exec(
      url.pathname,
    );
    const database = host.databases.find((item) => item.id === match?.[1]);
    if (database === undefined) {
      return json(route, 404);
    }
    const action = match?.[2];
    if (action === undefined && method === "GET") {
      return json(route, 200, details(database), database.version);
    }
    if (action === "/profiles") {
      const { profiles } = body as { profiles: string[] };
      if (profiles.length === 0) {
        return json(route, 400, {
          title: "One or more validation errors occurred.",
          errors: { profiles: ["A database offers at least one profile."] },
        });
      }
    }
    if (database.retiredAt !== null) {
      return json(route, 409, { title: "Database retired" });
    }
    const change =
      (action === undefined && method === "PUT") ||
      action === "/owners" ||
      action === "/profiles" ||
      action === "/retire";
    if (change) {
      const failed = precondition(route, database.version);
      if (failed !== undefined) {
        return failed;
      }
      database.version = nextVersion();
    }
    const { version } = database;
    if (action === undefined && method === "PUT") {
      Object.assign(database, body);
      return json(route, 200, { version }, version);
    }
    if (action === "/owners") {
      database.owners = body as Database["owners"];
      return json(route, 200, { ...database.owners, version }, version);
    }
    if (action === "/profiles") {
      database.profiles = (body as { profiles: string[] }).profiles;
      return json(
        route,
        200,
        { profiles: database.profiles, version },
        version,
      );
    }
    if (action === "/retire") {
      database.retiredAt = "2026-11-30T10:00:00Z";
      return json(
        route,
        200,
        { retiredAt: database.retiredAt, version },
        version,
      );
    }
    if (action === "/connection-check") {
      return json(route, 200, {
        outcome: "succeeded",
        serverVersion: "18.1",
        checkedAt: "2026-11-30T10:00:00Z",
      });
    }
    return json(route, 404);
  });

  return host;
}
