import type { Page, Route } from "@playwright/test";

// A fake host for the production build that `vite preview` serves: the session, the
// inventory's API, the access requests and policies, and the people directory, in memory,
// with the rules the real host enforces that the screens rely on, versions included: a change
// names the version it was made from in If-Match, answers 428 without one and 412 when another
// change came first.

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

interface Policy {
  approvals: number;
  maxDuration: string;
  autoApproval: { upTo: string; maxDuration: string } | null;
}

interface StoredPolicy extends Policy {
  version: string;
  modifiedBy: string;
  modifiedAt: string;
}

interface RequestEvent {
  kind: string;
  actor: string | null;
  at: string;
  comment: string | null;
}

/** An access request as the fake host keeps it; its status and grant state follow the clock. */
export interface AccessRecord {
  id: string;
  databaseId: string;
  requester: string;
  profile: string;
  minutes: number;
  reason: string;
  start: string | null;
  submittedAt: string;
  lapsesAt: string;
  decided: "pending" | "approved" | "refused" | "cancelled";
  policy: Policy & { source: string };
  approvedBy: string[];
  grantStart: string | null;
  grantEnd: string | null;
  closedAs: "relinquished" | "revoked" | null;
  closedAt: string | null;
  history: RequestEvent[];
  version: number;
}

export interface SessionUser {
  subject: string;
  name: string;
  roles: string[];
  groups: string[];
}

export interface FakeHost {
  databases: Database[];
  environments: Environment[];
  /** Every API call the app made, as the host received it. */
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
  accessRequests: AccessRecord[];
  /** Signs another user in: the next page load reads their session. */
  signInAs: (user: SessionUser | null) => void;
  /** Submits a request as `user`, as `POST /api/access/requests` would. */
  submit: (
    user: SessionUser,
    request: {
      databaseId: string;
      profile: string;
      minutes: number;
      reason: string;
    },
  ) => AccessRecord;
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
/** A named owner of both sample databases. */
export const owner: SessionUser = {
  subject: "carol",
  name: "Carol Owner",
  roles: [],
  groups: [],
};

const people = [
  { subject: "alice", name: "Alice Admin", email: "alice@example.com" },
  { subject: "bob", name: "Bob Reader", email: "bob@example.com" },
  { subject: "carol", name: "Carol Owner", email: "carol@example.com" },
  { subject: "dave", name: "Dave Developer", email: "dave@example.com" },
];

export const salesId = "0194f0c2-6b3a-7c1e-9a2f-3d4b5c6d7e8f";
export const billingId = "0194f0c2-6b3a-7c1e-9a2f-3d4b5c6d7e91";

const productionDefault: Policy = {
  approvals: 1,
  maxDuration: "08:00:00",
  autoApproval: null,
};
const defaultPolicies = new Map<string, Policy>([
  ["production", productionDefault],
  [
    "non-production",
    {
      approvals: 1,
      maxDuration: "7.00:00:00",
      autoApproval: { upTo: "read", maxDuration: "1.00:00:00" },
    },
  ],
]);

const profileOrder = ["read", "write", "admin"];
const minute = 60_000;
const day = 24 * 60 * minute;

function minutesOf(duration: string): number {
  const match = /^(?:(\d+)\.)?(\d{2}):(\d{2}):(\d{2})$/.exec(duration);
  if (match === null) {
    return Number.NaN;
  }
  const [, days = "0", hours = "0", minutes = "0"] = match;
  return Number(days) * 1440 + Number(hours) * 60 + Number(minutes);
}

function durationOf(minutes: number): string {
  const days = Math.floor(minutes / 1440);
  const hours = Math.floor((minutes % 1440) / 60);
  const rest = minutes % 60;
  const clock = `${String(hours).padStart(2, "0")}:${String(rest).padStart(2, "0")}:00`;
  return days > 0 ? `${String(days)}.${clock}` : clock;
}

export async function fakeHost(
  page: Page,
  user: SessionUser | null,
): Promise<FakeHost> {
  let xmin = 730;
  const nextVersion = () => String(++xmin);
  let current = user;
  const kindPolicies = new Map<string, StoredPolicy>();
  const databasePolicies = new Map<string, StoredPolicy>();

  const host: FakeHost = {
    databases: [
      {
        id: salesId,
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
      {
        id: billingId,
        name: "Billing (staging)",
        engine: "postgresql",
        environment: "staging",
        hosting: "self-managed",
        host: "billing-db.staging.example",
        port: 5432,
        catalog: "billing",
        connectionSecret: "billing-staging",
        owners: { users: ["carol"], groups: [] },
        profiles: ["read", "write"],
        retiredAt: null,
        // Registered before the others: an older row version, which leaves the versions the
        // inventory's tests expect untouched.
        version: "729",
      },
    ],
    environments: [
      { name: "production", kind: "production", version: nextVersion() },
      { name: "staging", kind: "non-production", version: nextVersion() },
    ],
    requests: [],
    nextVersion,
    accessRequests: [],
    signInAs: (next) => {
      current = next;
    },
    submit: (requester, asked) => create(requester, asked),
  };

  const isAdministrator = () =>
    current?.roles.includes("grant-inventory-admin") ?? false;
  const owns = (who: SessionUser | null, database: Database) =>
    who !== null &&
    (database.owners.users.includes(who.subject) ||
      database.owners.groups.some((group) => who.groups.includes(group)));
  const kindOf = (environment: string) =>
    host.environments.find((item) => item.name === environment)?.kind ??
    "production";
  const summary = (database: Database) => ({
    id: database.id,
    name: database.name,
    engine: database.engine,
    environment: database.environment,
    environmentKind: kindOf(database.environment),
    hosting: database.hosting,
    owners: database.owners,
    profiles: database.profiles,
    retiredAt: database.retiredAt,
    version: database.version,
  });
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
  const now = () => Date.now();
  const iso = (time: number) => new Date(time).toISOString();

  // Policies

  const kindPolicy = (kind: string) => {
    const stored = kindPolicies.get(kind);
    const policy = stored ?? defaultPolicies.get(kind) ?? productionDefault;
    return {
      kind,
      approvals: policy.approvals,
      maxDuration: policy.maxDuration,
      autoApproval: policy.autoApproval,
      isDefault: stored === undefined,
      version: stored?.version ?? null,
      modifiedBy: stored?.modifiedBy ?? null,
      modifiedAt: stored?.modifiedAt ?? null,
    };
  };
  const policyInForce = (database: Database) => {
    const kind = kindOf(database.environment);
    const own = databasePolicies.get(database.id);
    if (own !== undefined) {
      return {
        databaseId: database.id,
        environmentKind: kind,
        source: "database",
        approvals: own.approvals,
        maxDuration: own.maxDuration,
        autoApproval: own.autoApproval,
        version: own.version,
        modifiedBy: own.modifiedBy,
        modifiedAt: own.modifiedAt,
      };
    }
    const fallback = kindPolicy(kind);
    return {
      databaseId: database.id,
      environmentKind: kind,
      source: "environment-kind",
      approvals: fallback.approvals,
      maxDuration: fallback.maxDuration,
      autoApproval: fallback.autoApproval,
      version: null,
      modifiedBy: null,
      modifiedAt: null,
    };
  };
  /** The outcome of a versioned policy write: a problem status, or null to go on. A kind or
   * database without a stored policy has no version yet, so its first change names none. */
  const policyPrecondition = (
    stored: StoredPolicy | undefined,
    ifMatch: string | null,
  ): number | null => {
    if (stored === undefined) {
      return ifMatch === null ? null : 412;
    }
    if (ifMatch === null) {
      return 428;
    }
    return ifMatch === `"${stored.version}"` ? null : 412;
  };
  const store = (body: unknown): StoredPolicy | string => {
    const policy = body as Policy;
    const longest = minutesOf(policy.maxDuration);
    if (![1, 2].includes(policy.approvals) || !(longest >= 15)) {
      return "maxDuration";
    }
    if (
      policy.autoApproval !== null &&
      minutesOf(policy.autoApproval.maxDuration) > longest
    ) {
      return "autoApproval.maxDuration";
    }
    return {
      approvals: policy.approvals,
      maxDuration: policy.maxDuration,
      autoApproval: policy.autoApproval,
      version: nextVersion(),
      modifiedBy: current?.subject ?? "",
      modifiedAt: iso(now()),
    };
  };

  // Requests

  const statusOf = (record: AccessRecord) =>
    record.decided === "pending" && Date.parse(record.lapsesAt) <= now()
      ? "lapsed"
      : record.decided;
  const grantStateOf = (record: AccessRecord) => {
    if (record.decided !== "approved" || record.grantEnd === null) {
      return null;
    }
    if (record.closedAs !== null) {
      return record.closedAs;
    }
    if (Date.parse(record.grantEnd) <= now()) {
      return "expired";
    }
    return Date.parse(record.grantStart ?? "") > now() ? "scheduled" : "active";
  };
  const hasOpenGrant = (record: AccessRecord) =>
    ["scheduled", "active"].includes(grantStateOf(record) ?? "");
  const databaseOf = (record: AccessRecord) =>
    host.databases.find((item) => item.id === record.databaseId);
  const actionsOf = (record: AccessRecord) => {
    const database = databaseOf(record);
    const me = current;
    if (database === undefined || me === null) {
      return [];
    }
    const actions: string[] = [];
    const pending = statusOf(record) === "pending";
    if (
      pending &&
      database.retiredAt === null &&
      owns(me, database) &&
      me.subject !== record.requester &&
      !record.approvedBy.includes(me.subject)
    ) {
      actions.push("approve", "refuse");
    }
    if (pending && me.subject === record.requester) {
      actions.push("cancel");
    }
    if (hasOpenGrant(record) && me.subject === record.requester) {
      actions.push("relinquish");
    }
    if (hasOpenGrant(record) && (isAdministrator() || owns(me, database))) {
      actions.push("revoke");
    }
    return actions;
  };
  const describe = (record: AccessRecord) => {
    const database = databaseOf(record);
    const state = grantStateOf(record);
    return {
      id: record.id,
      database: {
        id: record.databaseId,
        name: database?.name ?? "",
        environmentKind: kindOf(database?.environment ?? "production"),
      },
      requester: record.requester,
      profile: record.profile,
      duration: durationOf(record.minutes),
      reason: record.reason,
      start: record.start,
      submittedAt: record.submittedAt,
      lapsesAt: record.lapsesAt,
      status: statusOf(record),
      policy: record.policy,
      approvalsReceived: record.approvedBy.length,
      grant:
        state === null
          ? null
          : {
              state,
              start: record.grantStart,
              end: record.grantEnd,
              closedAt: record.closedAt,
            },
      actions: actionsOf(record),
      history: record.history,
      version: String(record.version),
    };
  };
  const sees = (record: AccessRecord) => {
    const database = databaseOf(record);
    return (
      current !== null &&
      database !== undefined &&
      (current.subject === record.requester ||
        isAdministrator() ||
        owns(current, database))
    );
  };
  const grant = (record: AccessRecord, at: number) => {
    record.decided = "approved";
    const start = record.start === null ? at : Date.parse(record.start);
    record.grantStart = iso(start);
    record.grantEnd = iso(start + record.minutes * minute);
  };
  /** The policy that judges `requester`'s request: as the host, no one is approved by a policy
   * they may change (an owner, an administrator). */
  const judgedPolicy = (requester: SessionUser, database: Database) => {
    const policy = policyInForce(database);
    const mayChange =
      requester.roles.includes("grant-inventory-admin") ||
      owns(requester, database);
    return mayChange ? { ...policy, autoApproval: null } : policy;
  };
  const approvesAlone = (policy: Policy, profile: string, minutes: number) =>
    policy.autoApproval !== null &&
    profileOrder.indexOf(profile) <=
      profileOrder.indexOf(policy.autoApproval.upTo) &&
    minutes <= minutesOf(policy.autoApproval.maxDuration);
  function create(
    requester: SessionUser,
    asked: {
      databaseId: string;
      profile: string;
      minutes: number;
      reason: string;
      start?: string | null;
    },
  ): AccessRecord {
    const database = host.databases.find(
      (item) => item.id === asked.databaseId,
    );
    if (database === undefined) {
      throw new Error(`No database ${asked.databaseId}.`);
    }
    const policy = judgedPolicy(requester, database);
    const at = now();
    const start = asked.start ?? null;
    const record: AccessRecord = {
      id: `0194f0c2-aaaa-7c1e-9a2f-${String(host.accessRequests.length + 1).padStart(12, "0")}`,
      databaseId: database.id,
      requester: requester.subject,
      profile: asked.profile,
      minutes: asked.minutes,
      reason: asked.reason,
      start,
      submittedAt: iso(at),
      lapsesAt: iso(
        start === null ? at + day : Date.parse(start) + asked.minutes * minute,
      ),
      decided: "pending",
      policy: {
        source: policy.source,
        approvals: policy.approvals,
        maxDuration: policy.maxDuration,
        autoApproval: policy.autoApproval,
      },
      approvedBy: [],
      grantStart: null,
      grantEnd: null,
      closedAs: null,
      closedAt: null,
      history: [
        {
          kind: "submitted",
          actor: requester.subject,
          at: iso(at),
          comment: null,
        },
      ],
      version: Number(nextVersion()),
    };
    if (approvesAlone(policy, asked.profile, asked.minutes)) {
      grant(record, at);
      record.history.push({
        kind: "approved-by-policy",
        actor: null,
        at: iso(at),
        comment: null,
      });
    }
    host.accessRequests.push(record);
    return record;
  }

  await page.route("**/bff/user", (route) =>
    current === null ? json(route, 401) : json(route, 200, current),
  );

  const log = async (route: Route) => {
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
    return { url, method, body, ifMatch };
  };

  await page.route("**/api/identity/**", async (route) => {
    const { url } = await log(route);
    if (url.pathname !== "/api/identity/people") {
      return json(route, 404);
    }
    const subjects = url.searchParams.getAll("subject");
    const text = url.searchParams.get("search")?.toLowerCase() ?? null;
    return json(
      route,
      200,
      people.filter(
        (person) =>
          (subjects.length === 0 || subjects.includes(person.subject)) &&
          (text === null ||
            person.subject.startsWith(text) ||
            person.name.toLowerCase().includes(text) ||
            person.email.toLowerCase().includes(text)),
      ),
    );
  });

  await page.route("**/api/access/**", async (route) => {
    const { url, method, body, ifMatch } = await log(route);
    const path = url.pathname.replace(/^\/api\/access/, "");
    const me = current;
    if (me === null) {
      return json(route, 401);
    }

    if (path === "/policies" && method === "GET") {
      return json(route, 200, [...defaultPolicies.keys()].map(kindPolicy));
    }
    const kindMatch = /^\/policies\/([a-z-]+)$/.exec(path);
    if (kindMatch !== null && method === "PUT") {
      const kind = (kindMatch[1] as string | undefined) ?? "";
      if (!isAdministrator()) {
        return json(route, 403);
      }
      const status = policyPrecondition(kindPolicies.get(kind), ifMatch);
      if (status !== null) {
        return json(
          route,
          status,
          status === 428 ? versionRequired : versionStale,
        );
      }
      const stored = store(body);
      if (typeof stored === "string") {
        return json(route, 400, {
          title: "Invalid",
          errors: { [stored]: ["Out of bounds."] },
        });
      }
      kindPolicies.set(kind, stored);
      return json(route, 200, kindPolicy(kind));
    }

    const databaseMatch = /^\/databases\/([^/]+)\/(policy|grants)$/.exec(path);
    if (databaseMatch !== null) {
      const database = host.databases.find(
        (item) => item.id === databaseMatch[1],
      );
      if (database === undefined) {
        return json(route, 404);
      }
      const manages = isAdministrator() || owns(me, database);
      if (databaseMatch[2] === "grants") {
        if (!manages) {
          return json(route, 403, { title: "Not an owner" });
        }
        return json(
          route,
          200,
          host.accessRequests
            .filter(
              (record) =>
                record.databaseId === database.id && hasOpenGrant(record),
            )
            .map(describe),
        );
      }
      if (method === "GET") {
        return json(route, 200, policyInForce(database));
      }
      if (!manages) {
        return json(route, 403, { title: "Not an owner" });
      }
      const status = policyPrecondition(
        databasePolicies.get(database.id),
        ifMatch,
      );
      if (method === "DELETE") {
        if (!databasePolicies.has(database.id)) {
          return json(route, 404, { title: "No policy of its own" });
        }
        if (status !== null) {
          return json(
            route,
            status,
            status === 428 ? versionRequired : versionStale,
          );
        }
        databasePolicies.delete(database.id);
        return json(route, 200, policyInForce(database));
      }
      if (status !== null) {
        return json(
          route,
          status,
          status === 428 ? versionRequired : versionStale,
        );
      }
      const stored = store(body);
      if (typeof stored === "string") {
        return json(route, 400, {
          title: "Invalid",
          errors: { [stored]: ["Out of bounds."] },
        });
      }
      databasePolicies.set(database.id, stored);
      return json(route, 200, policyInForce(database));
    }

    if (path === "/approvals" && method === "GET") {
      return json(
        route,
        200,
        host.accessRequests
          .filter((record) => actionsOf(record).includes("approve"))
          .sort((a, b) => a.submittedAt.localeCompare(b.submittedAt))
          .map(describe),
      );
    }

    if (path === "/requests" && method === "GET") {
      return json(
        route,
        200,
        host.accessRequests
          .filter((record) => record.requester === me.subject)
          .reverse()
          .map(describe),
      );
    }
    if (path === "/requests" && method === "POST") {
      const asked = body as {
        databaseId: string;
        profile: string;
        duration: string;
        reason: string;
        start: string | null;
      };
      const database = host.databases.find(
        (item) => item.id === asked.databaseId,
      );
      if (database === undefined) {
        return json(route, 404);
      }
      const minutes = minutesOf(asked.duration);
      if (!database.profiles.includes(asked.profile)) {
        return json(route, 400, {
          title: "Invalid",
          errors: { profile: ["The database does not offer this profile."] },
        });
      }
      if (minutes > minutesOf(policyInForce(database).maxDuration)) {
        return json(route, 400, {
          title: "Invalid",
          errors: { duration: ["Too long."] },
        });
      }
      // As the host: a request the policy does not approve alone needs an owner other than
      // the requester, and any group may hold one.
      const policy = judgedPolicy(me, database);
      const approvers = database.owners.users.filter(
        (owner) => owner !== me.subject,
      ).length;
      if (
        !approvesAlone(policy, asked.profile, minutes) &&
        database.owners.groups.length === 0 &&
        approvers < policy.approvals
      ) {
        return json(route, 409, {
          title: "Database not requestable",
          detail: "No owner other than you can approve this request.",
        });
      }
      const open = host.accessRequests.some(
        (record) =>
          record.databaseId === database.id &&
          record.requester === me.subject &&
          (statusOf(record) === "pending" || hasOpenGrant(record)),
      );
      if (open) {
        return json(route, 409, { title: "Request already open" });
      }
      const record = create(me, { ...asked, minutes });
      return json(route, 201, describe(record));
    }

    const requestMatch = /^\/requests\/([^/]+)(?:\/([a-z]+))?$/.exec(path);
    const record = host.accessRequests.find(
      (item) => item.id === requestMatch?.[1],
    );
    if (requestMatch === null || record === undefined || !sees(record)) {
      return json(route, 404);
    }
    // The action is absent from a read of the request itself.
    const action = requestMatch[2] as string | undefined;
    if (action === undefined && method === "GET") {
      return json(route, 200, describe(record));
    }
    if (action === undefined || method !== "POST") {
      return json(route, 404);
    }
    if (!actionsOf(record).includes(action)) {
      return json(route, 409, {
        title: "Not allowed now",
        detail: `You may not ${action} this request now.`,
      });
    }
    // As the host: a revocation carries a reason, a decision a comment; a
    // blank one is keyed by its JSON path.
    const text =
      (body as { comment?: string | null; reason?: string } | undefined) ?? {};
    const comment = (action === "revoke" ? text.reason : text.comment) ?? null;
    if (
      ["refuse", "revoke"].includes(action) &&
      (comment ?? "").trim() === ""
    ) {
      return json(route, 400, {
        title: "Invalid",
        errors: {
          [action === "revoke" ? "$.reason" : "$.comment"]: ["Required."],
        },
      });
    }
    const at = now();
    record.version = Number(nextVersion());
    if (action === "approve") {
      record.approvedBy.push(me.subject);
      record.history.push({
        kind: "approved",
        actor: me.subject,
        at: iso(at),
        comment,
      });
      if (record.approvedBy.length >= record.policy.approvals) {
        grant(record, at);
      }
    } else if (action === "refuse") {
      record.decided = "refused";
      record.history.push({
        kind: "refused",
        actor: me.subject,
        at: iso(at),
        comment,
      });
    } else if (action === "cancel") {
      record.decided = "cancelled";
      record.history.push({
        kind: "cancelled",
        actor: me.subject,
        at: iso(at),
        comment: null,
      });
    } else {
      record.closedAs = action === "relinquish" ? "relinquished" : "revoked";
      record.closedAt = iso(at);
      record.history.push({
        kind: record.closedAs,
        actor: me.subject,
        at: iso(at),
        comment: action === "revoke" ? comment : null,
      });
    }
    return json(route, 200, describe(record));
  });

  await page.route("**/api/inventory/**", async (route) => {
    const { url, method, body, ifMatch } = await log(route);
    // One strong entity tag; anything else (none, *, a weak tag, a list) names no version.
    const named = /^"(0|[1-9][0-9]*)"$/.exec(ifMatch?.trim() ?? "")?.[1];
    const precondition = (route: Route, stored: string) =>
      named === undefined
        ? json(route, 428, versionRequired)
        : named === stored
          ? undefined
          : json(route, 412, versionStale);

    if (method !== "GET" && !isAdministrator()) {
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
      // As the host: summaries (no endpoint, no audit fields), filtered by status, environment
      // and kind, by name; only an administrator lists retired databases.
      const retired = url.searchParams.get("status") === "retired";
      if (retired && !isAdministrator()) {
        return json(route, 403);
      }
      const environment = url.searchParams.get("environment");
      const kind = url.searchParams.get("kind");
      return json(
        route,
        200,
        host.databases
          .filter((database) => (database.retiredAt !== null) === retired)
          .filter(
            (database) =>
              isAdministrator() ||
              database.owners.users.length + database.owners.groups.length > 0,
          )
          .filter(
            (database) =>
              (environment === null || database.environment === environment) &&
              (kind === null || kindOf(database.environment) === kind),
          )
          .sort((a, b) => a.name.localeCompare(b.name))
          .map(summary),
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
