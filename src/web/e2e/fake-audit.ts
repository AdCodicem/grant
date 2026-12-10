import type { Page, Route } from "@playwright/test";

import {
  billingId,
  salesId,
  type FakeHost,
  type SessionUser,
} from "./fake-host.ts";

// The audit trail of the fake host, kept apart from it: a fixed list of records and the
// rules the real host applies to reading them (the reader's scope, the filters, the cursor,
// the export, the integrity check reserved to auditors and inventory administrators).

export interface AuditRecord {
  sequence: number;
  eventId: string;
  occurredAt: string;
  recordedAt: string;
  actor: string;
  action: string;
  category: string;
  outcome: string;
  targets: { type: string; id: string }[];
  reason: string | null;
  details: Record<string, unknown> | null;
  clientAddress: string | null;
  userAgent: string | null;
  traceId: string | null;
  previousHash: string;
  hash: string;
}

export const auditor: SessionUser = {
  subject: "erin",
  name: "Erin Auditor",
  roles: ["grant-auditor"],
  groups: [],
};

const requestId = "0194f0c2-aaaa-7c1e-9a2f-000000000001";
const minute = 60_000;
const start = Date.parse("2026-12-01T08:00:00Z");

type Action = Pick<AuditRecord, "actor" | "action" | "category" | "outcome"> &
  Partial<Pick<AuditRecord, "targets" | "reason" | "details">>;

/** What happened, oldest first: a few changes, then many sign-ins, then a refused call. */
const actions: Action[] = [
  {
    actor: "alice",
    action: "inventory.database.registered",
    category: "change",
    outcome: "succeeded",
    targets: [
      { type: "database", id: salesId },
      { type: "environment", id: "production" },
    ],
    details: { databaseId: salesId, name: "Sales (production)" },
  },
  {
    actor: "alice",
    action: "inventory.database.registered",
    category: "change",
    outcome: "succeeded",
    targets: [
      { type: "database", id: billingId },
      { type: "environment", id: "staging" },
    ],
    details: { databaseId: billingId, name: "Billing (staging)" },
  },
  {
    actor: "alice",
    action: "inventory.database.edited",
    category: "change",
    outcome: "succeeded",
    targets: [
      { type: "database", id: salesId },
      { type: "environment", id: "production" },
    ],
    details: {
      databaseId: salesId,
      environment: "production",
      host: {
        previous: "old-sales.internal.example",
        current: "sales-db.internal.example",
      },
    },
  },
  {
    actor: "bob",
    action: "access.request.submitted",
    category: "change",
    outcome: "succeeded",
    targets: [
      { type: "request", id: requestId },
      { type: "database", id: salesId },
    ],
    reason: "INC-4211: fix the failed invoices",
  },
  {
    actor: "carol",
    action: "access.request.approved",
    category: "change",
    outcome: "succeeded",
    targets: [
      { type: "request", id: requestId },
      { type: "database", id: salesId },
    ],
    reason: "Go ahead.",
  },
  ...Array.from({ length: 55 }, (_, index): Action => ({
    actor: ["alice", "carol", "dave"][index % 3] ?? "dave",
    action: "security.session.signed-in",
    category: "security",
    outcome: "succeeded",
  })),
  {
    actor: "bob",
    action: "security.call.refused",
    category: "security",
    outcome: "refused",
    reason: "not allowed",
    details: { method: "PUT", path: "/api/access/policies", status: 403 },
  },
];

const hashOf = (sequence: number) => sequence.toString(16).padStart(64, "0");

export const auditRecords: AuditRecord[] = actions.map((action, index) => {
  const sequence = index + 1;
  const at = new Date(start + sequence * minute).toISOString();
  return {
    sequence,
    eventId: `0194f0c2-eeee-7c1e-9a2f-${String(sequence).padStart(12, "0")}`,
    occurredAt: at,
    recordedAt: at,
    targets: [],
    reason: null,
    details: null,
    clientAddress: "203.0.113.7",
    userAgent: "Mozilla/5.0",
    traceId: hashOf(sequence).slice(32),
    previousHash: hashOf(sequence - 1),
    hash: hashOf(sequence),
    ...action,
  };
});

/** Serves the audit trail to `user`, with `host`'s databases deciding whom they belong to. */
export async function fakeAudit(
  page: Page,
  host: FakeHost,
  user: SessionUser,
): Promise<void> {
  const readsAll =
    user.roles.includes("grant-auditor") ||
    user.roles.includes("grant-inventory-admin");
  const owned = new Set(
    host.databases
      .filter(
        (database) =>
          database.owners.users.includes(user.subject) ||
          database.owners.groups.some((group) => user.groups.includes(group)),
      )
      .map((database) => database.id),
  );
  const concerns = (record: AuditRecord, database: string) =>
    record.targets.some(
      (target) => target.type === "database" && target.id === database,
    );
  const visible = (record: AuditRecord) =>
    readsAll ||
    record.actor === user.subject ||
    [...owned].some((database) => concerns(record, database));

  const json = (route: Route, status: number, body?: unknown) =>
    route.fulfill({
      status,
      contentType:
        status >= 400 ? "application/problem+json" : "application/json",
      ...(body === undefined ? {} : { body: JSON.stringify(body) }),
    });

  const matching = (query: URLSearchParams) => {
    const from = query.get("from");
    const to = query.get("to");
    return auditRecords.filter((record) => {
      const at = Date.parse(record.occurredAt);
      const equals = (name: string, value: string) =>
        !query.has(name) || query.get(name) === value;
      return (
        visible(record) &&
        (from === null || at >= Date.parse(from)) &&
        (to === null || at < Date.parse(to)) &&
        equals("actor", record.actor) &&
        equals("action", record.action) &&
        equals("category", record.category) &&
        equals("outcome", record.outcome) &&
        (!query.has("database") ||
          concerns(record, query.get("database") ?? ""))
      );
    });
  };

  await page.route("**/api/audit/**", async (route) => {
    const url = new URL(route.request().url());
    host.requests.push({
      method: route.request().method(),
      path: url.pathname + url.search,
      body: undefined,
      csrf: null,
      ifMatch: null,
    });
    const query = url.searchParams;

    if (url.pathname === "/api/audit/records") {
      const limit = Number(query.get("limit") ?? "50");
      const before = Number(query.get("before") ?? Number.MAX_SAFE_INTEGER);
      const newestFirst = matching(query)
        .filter((record) => record.sequence < before)
        .reverse();
      const items = newestFirst.slice(0, limit);
      const last = items.at(-1);
      return json(route, 200, {
        items,
        nextCursor:
          newestFirst.length > limit && last !== undefined
            ? last.sequence
            : null,
      });
    }
    if (url.pathname === "/api/audit/records/export") {
      const records = matching(query);
      const csv = query.get("format") === "csv";
      return route.fulfill({
        status: 200,
        contentType: csv ? "text/csv" : "application/jsonl",
        headers: {
          "Content-Disposition": `attachment; filename=audit-records-20261210T090000Z.${csv ? "csv" : "jsonl"}`,
        },
        body: csv
          ? [
              "sequence,action,actor",
              ...records.map(
                (record) =>
                  `${String(record.sequence)},${record.action},${record.actor}`,
              ),
            ].join("\r\n")
          : records.map((record) => JSON.stringify(record)).join("\n"),
      });
    }
    const one = /^\/api\/audit\/records\/(\d+)$/.exec(url.pathname);
    if (one !== null) {
      const record = auditRecords.find(
        (item) => String(item.sequence) === one[1],
      );
      return record === undefined || !visible(record)
        ? json(route, 404)
        : json(route, 200, record);
    }
    if (url.pathname === "/api/audit/integrity") {
      if (!readsAll) {
        return json(route, 403);
      }
      return json(route, 200, {
        intact: true,
        checked: auditRecords.length,
        anchorSequence: 0,
        anchorHash: hashOf(0),
        lastSequence: auditRecords.length,
        firstBrokenSequence: null,
      });
    }
    return json(route, 404);
  });
}
