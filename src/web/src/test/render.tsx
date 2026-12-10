import { MantineProvider } from "@mantine/core";
import { Notifications } from "@mantine/notifications";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render } from "@testing-library/react";
import { createMemoryRouter, RouterProvider } from "react-router";
import { vi } from "vitest";

import type { AccessRequest, DatabasePolicy, KindPolicy } from "../api/access";
import type { AuditRecord } from "../api/audit";
import type { Person } from "../api/identity";
import type { DatabaseDetails, DatabaseSummary } from "../api/inventory";
import type { SessionUser } from "../api/session";
import { routes } from "../routes";

/** A request the app sent, as the fake host received it. */
export interface SentRequest {
  method: string;
  url: string;
  headers: Record<string, string>;
  body: unknown;
}

type Handler = (
  request: SentRequest,
) => { status: number; body?: unknown } | undefined;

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

/** An owner of the sales database, by name: neither an administrator nor in its group. */
export const owner: SessionUser = {
  subject: "carol",
  name: "Carol Owner",
  roles: [],
  groups: [],
};

/** An auditor: reads the whole audit trail, changes nothing. */
export const auditor: SessionUser = {
  subject: "erin",
  name: "Erin Auditor",
  roles: ["grant-auditor"],
  groups: [],
};

/** The people directory: who signed in. */
export const people: Person[] = [
  { subject: "alice", name: "Alice Admin", email: "alice@example.com" },
  { subject: "bob", name: "Bob Reader", email: "bob@example.com" },
  { subject: "carol", name: "Carol Owner", email: "carol@example.com" },
  { subject: "dave", name: "Dave Developer", email: "dave@example.com" },
];

export const sales: DatabaseDetails = {
  id: "0194f0c2-6b3a-7c1e-9a2f-3d4b5c6d7e8f",
  name: "Sales (production)",
  engine: "postgresql",
  environment: "production",
  environmentKind: "production",
  hosting: "self-managed",
  host: "sales-db.internal.example",
  port: 5432,
  catalog: "sales",
  connectionSecret: "sales-production",
  owners: { users: ["carol"], groups: ["sales-dba"] },
  profiles: ["read", "write"],
  retiredAt: null,
  createdBy: "alice",
  createdAt: "2026-11-30T09:00:00Z",
  modifiedBy: "alice",
  modifiedAt: "2026-11-30T09:00:00Z",
  version: "731",
};

export const hr: DatabaseSummary = {
  id: "0194f0c2-6b3a-7c1e-9a2f-3d4b5c6d7e90",
  name: "HR (staging)",
  engine: "sqlserver",
  environment: "staging",
  environmentKind: "non-production",
  hosting: "azure",
  owners: { users: [], groups: [] },
  profiles: ["read"],
  retiredAt: null,
  version: "732",
};

/** The policy that decides the sales database's requests: the production kind's default. */
export const salesPolicy: DatabasePolicy = {
  databaseId: sales.id,
  environmentKind: "production",
  source: "environment-kind",
  approvals: 1,
  maxDuration: "08:00:00",
  autoApproval: null,
  version: null,
  modifiedBy: null,
  modifiedAt: null,
};

/** The environment kinds' policies: production changed once, non-production the default. */
export const kindPolicies: KindPolicy[] = [
  {
    kind: "production",
    approvals: 1,
    maxDuration: "08:00:00",
    autoApproval: null,
    isDefault: false,
    version: "731",
    modifiedBy: "alice",
    modifiedAt: "2026-12-01T09:00:00Z",
  },
  {
    kind: "non-production",
    approvals: 1,
    maxDuration: "7.00:00:00",
    autoApproval: { upTo: "read", maxDuration: "1.00:00:00" },
    isDefault: true,
    version: null,
    modifiedBy: null,
    modifiedAt: null,
  },
];

/** Bob's pending request for write access to the sales database. */
export const pendingRequest: AccessRequest = {
  id: "0194f0c2-aaaa-7c1e-9a2f-000000000001",
  database: {
    id: sales.id,
    name: sales.name,
    environmentKind: "production",
  },
  requester: "bob",
  profile: "write",
  duration: "04:00:00",
  reason: "INC-4211: fix the failed invoices",
  start: null,
  submittedAt: "2026-12-09T08:00:00Z",
  lapsesAt: "2026-12-10T08:00:00Z",
  status: "pending",
  policy: {
    source: "environment-kind",
    approvals: 1,
    maxDuration: "08:00:00",
    autoApproval: null,
  },
  approvalsReceived: 0,
  grant: null,
  actions: [],
  history: [
    {
      kind: "submitted",
      actor: "bob",
      at: "2026-12-09T08:00:00Z",
      comment: null,
    },
  ],
  version: "901",
};

/** Bob's active grant of read access to the sales database, approved by Carol. */
export const activeGrant: AccessRequest = {
  ...pendingRequest,
  id: "0194f0c2-aaaa-7c1e-9a2f-000000000002",
  profile: "read",
  duration: "08:00:00",
  reason: "Monthly report",
  status: "approved",
  approvalsReceived: 1,
  grant: {
    state: "active",
    start: "2026-12-09T09:00:00Z",
    end: "2026-12-09T17:00:00Z",
    closedAt: null,
  },
  history: [
    {
      kind: "submitted",
      actor: "bob",
      at: "2026-12-09T08:30:00Z",
      comment: null,
    },
    {
      kind: "approved",
      actor: "carol",
      at: "2026-12-09T09:00:00Z",
      comment: "Fine for the report.",
    },
  ],
  version: "902",
};

/** Alice's edit of the sales database: its host changed. */
export const editRecord: AuditRecord = {
  sequence: 42,
  eventId: "0194f0c2-eeee-7c1e-9a2f-000000000042",
  occurredAt: "2026-12-09T10:00:00Z",
  recordedAt: "2026-12-09T10:00:01Z",
  actor: "alice",
  action: "inventory.database.edited",
  category: "change",
  outcome: "succeeded",
  targets: [
    { type: "database", id: sales.id },
    { type: "environment", id: "production" },
  ],
  reason: null,
  details: {
    databaseId: sales.id,
    environment: "production",
    host: {
      previous: "old-sales.internal.example",
      current: "sales-db.internal.example",
    },
  },
  clientAddress: "203.0.113.7",
  userAgent: "Mozilla/5.0 (X11; Linux x86_64)",
  traceId: "4bf92f3577b34da6a3ce929d0e0e4736",
  previousHash: "a".repeat(64),
  hash: "b".repeat(64),
};

/** Bob's refused call, the newest record. */
export const refusedRecord: AuditRecord = {
  ...editRecord,
  sequence: 43,
  eventId: "0194f0c2-eeee-7c1e-9a2f-000000000043",
  occurredAt: "2026-12-09T11:00:00Z",
  recordedAt: "2026-12-09T11:00:00Z",
  actor: "bob",
  action: "security.call.refused",
  category: "security",
  outcome: "refused",
  targets: [],
  reason: "not allowed",
  details: { method: "PUT", path: "/api/access/policies", status: 403 },
  previousHash: "b".repeat(64),
  hash: "c".repeat(64),
};

/** The answer the fake host gives a people directory call. */
function directory(url: string): Person[] {
  const query = new URL(url, "http://localhost").searchParams;
  const subjects = query.getAll("subject");
  const text = query.get("search")?.toLowerCase() ?? null;
  return people.filter(
    (person) =>
      (subjects.length === 0 || subjects.includes(person.subject)) &&
      (text === null ||
        person.subject.startsWith(text) ||
        (person.name ?? "").toLowerCase().includes(text) ||
        (person.email ?? "").toLowerCase().includes(text)),
  );
}

/**
 * Renders the app at <paramref name="path"/> against a fake host: <paramref name="handlers"/>
 * answer first, then the defaults (the session, the environments, the lists).
 */
export function renderApp(
  path: string,
  user: SessionUser | null,
  handlers: Handler[] = [],
) {
  const requests: SentRequest[] = [];
  const defaults: Handler = ({ method, url }) => {
    if (url === "/bff/user") {
      return user === null ? { status: 401 } : { status: 200, body: user };
    }
    if (method === "GET" && url === "/api/inventory/environments") {
      return {
        status: 200,
        body: [
          { name: "production", kind: "production", version: "701" },
          { name: "staging", kind: "non-production", version: "702" },
        ],
      };
    }
    if (method === "GET" && url.startsWith("/api/inventory/databases?")) {
      return { status: 200, body: [sales, hr] };
    }
    if (method === "GET" && url === `/api/inventory/databases/${sales.id}`) {
      return { status: 200, body: sales };
    }
    if (method === "GET" && url.startsWith("/api/identity/people?")) {
      return { status: 200, body: directory(url) };
    }
    if (method === "GET" && url === "/api/access/approvals") {
      return { status: 200, body: [] };
    }
    if (method === "GET" && url === "/api/access/requests") {
      return { status: 200, body: [] };
    }
    if (method === "GET" && url === "/api/access/policies") {
      return { status: 200, body: kindPolicies };
    }
    if (
      method === "GET" &&
      url === `/api/access/databases/${sales.id}/policy`
    ) {
      return { status: 200, body: salesPolicy };
    }
    if (
      method === "GET" &&
      url === `/api/access/databases/${sales.id}/grants`
    ) {
      return { status: 200, body: [] };
    }
    return undefined;
  };

  vi.stubGlobal(
    "fetch",
    vi.fn((input: string, init?: RequestInit) => {
      const request: SentRequest = {
        method: init?.method ?? "GET",
        url: input,
        headers: (init?.headers ?? {}) as Record<string, string>,
        body:
          typeof init?.body === "string" ? JSON.parse(init.body) : undefined,
      };
      requests.push(request);
      const answer = [...handlers, defaults]
        .map((handler) => handler(request))
        .find((result) => result !== undefined) ?? {
        status: 404,
      };
      const json =
        answer.body === undefined ? null : JSON.stringify(answer.body);
      return Promise.resolve(
        new Response(answer.status === 204 ? null : json, {
          status: answer.status,
          headers: {
            "Content-Type":
              answer.status >= 400
                ? "application/problem+json"
                : "application/json",
          },
        }),
      );
    }),
  );

  const router = createMemoryRouter(routes, { initialEntries: [path] });
  const queryClient = new QueryClient({
    defaultOptions: { queries: { retry: false } },
  });
  render(
    <MantineProvider env="test">
      <Notifications />
      <QueryClientProvider client={queryClient}>
        <RouterProvider router={router} />
      </QueryClientProvider>
    </MantineProvider>,
  );
  return { requests, router };
}
