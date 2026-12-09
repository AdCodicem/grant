import type { Page, Route } from "@playwright/test";

// A fake host for the production build that `vite preview` serves: the session and the
// inventory's API, in memory, with the rules the real host enforces that the screens rely on.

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
}

export interface FakeHost {
  databases: Database[];
  requests: {
    method: string;
    path: string;
    body: unknown;
    csrf: string | null;
  }[];
}

const environments = [
  { name: "production", kind: "production" },
  { name: "staging", kind: "non-production" },
];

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
      },
    ],
    requests: [],
  };
  const isAdministrator =
    user?.roles.includes("grant-inventory-admin") ?? false;
  const kindOf = (environment: string) =>
    environments.find((item) => item.name === environment)?.kind ??
    "production";
  const details = (database: Database) => ({
    ...database,
    environmentKind: kindOf(database.environment),
    createdBy: "alice",
    createdAt: "2026-11-30T09:00:00Z",
    modifiedBy: "alice",
    modifiedAt: "2026-11-30T09:00:00Z",
  });
  const json = (route: Route, status: number, body?: unknown) =>
    route.fulfill({
      status,
      contentType:
        status >= 400 ? "application/problem+json" : "application/json",
      ...(body === undefined ? {} : { body: JSON.stringify(body) }),
    });

  await page.route("**/bff/user", (route) =>
    user === null ? json(route, 401) : json(route, 200, user),
  );

  await page.route("**/api/inventory/**", async (route) => {
    const request = route.request();
    const url = new URL(request.url());
    const method = request.method();
    const body: unknown =
      request.postData() === null ? undefined : request.postDataJSON();
    host.requests.push({
      method,
      path: url.pathname,
      body,
      csrf: await request.headerValue("X-CSRF"),
    });

    if (method !== "GET" && !isAdministrator) {
      return json(route, 403);
    }
    if (url.pathname === "/api/inventory/environments") {
      return json(route, 200, environments);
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
      const registration = body as Omit<Database, "id" | "retiredAt">;
      const id = `0194f0c2-6b3a-7c1e-9a2f-${String(host.databases.length).padStart(12, "0")}`;
      host.databases.push({ ...registration, id, retiredAt: null });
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
      return json(route, 200, details(database));
    }
    if (database.retiredAt !== null) {
      return json(route, 409, { title: "Database retired" });
    }
    if (action === undefined && method === "PUT") {
      Object.assign(database, body);
      return json(route, 204);
    }
    if (action === "/owners") {
      database.owners = body as Database["owners"];
      return json(route, 200, database.owners);
    }
    if (action === "/profiles") {
      const { profiles } = body as { profiles: string[] };
      if (profiles.length === 0) {
        return json(route, 400, {
          title: "One or more validation errors occurred.",
          errors: { profiles: ["A database offers at least one profile."] },
        });
      }
      database.profiles = profiles;
      return json(route, 200, { profiles });
    }
    if (action === "/retire") {
      database.retiredAt = "2026-11-30T10:00:00Z";
      return json(route, 204);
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
