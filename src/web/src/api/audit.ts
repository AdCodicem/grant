import { api } from "./client";

// The Audit module's HTTP contract (docs/website/docs/reference): enumerations travel as
// lowercase names, instants as ISO 8601 strings, absent values as null. The host answers
// only the records the caller may see: every record for auditors and inventory
// administrators, those about their databases for owners, their own actions for everyone.

export type AuditCategory = "change" | "security" | "privileged" | "read";
export type AuditOutcome = "succeeded" | "failed" | "refused";
export type AuditExportFormat = "jsonl" | "csv";

/** What a record concerns: a database by its identifier, an environment by its name, and so on. */
export interface AuditTarget {
  type: string;
  id: string;
}

export interface AuditRecord {
  sequence: number;
  eventId: string;
  occurredAt: string;
  recordedAt: string;
  actor: string;
  action: string;
  category: AuditCategory;
  outcome: AuditOutcome;
  targets: AuditTarget[];
  reason: string | null;
  /** What is particular to the action; null when nothing is. */
  details: Record<string, unknown> | null;
  clientAddress: string | null;
  userAgent: string | null;
  traceId: string | null;
  previousHash: string;
  hash: string;
}

/** A page of records, newest first. */
export interface AuditRecordPage {
  items: AuditRecord[];
  /** The `before` to pass for the next page; null on the last one. */
  nextCursor: number | null;
}

/** Whether the hash chain holds, from its anchor to its newest record. */
export interface IntegrityReport {
  intact: boolean;
  checked: number;
  anchorSequence: number;
  anchorHash: string;
  lastSequence: number | null;
  firstBrokenSequence: number | null;
}

/** Which records to read; every criterion left null matches every record. */
export interface AuditFilters {
  /** The first instant, inclusive. */
  from: string | null;
  /** The instant, exclusive, before which the actions happened. */
  to: string | null;
  actor: string | null;
  /** A database's identifier. */
  database: string | null;
  action: string | null;
  category: AuditCategory | null;
  outcome: AuditOutcome | null;
}

const base = "/api/audit";

/** The query string of the filters, the criteria left null left out. */
function filterQuery(filters: AuditFilters): URLSearchParams {
  const query = new URLSearchParams();
  const names: (keyof AuditFilters)[] = [
    "from",
    "to",
    "actor",
    "database",
    "action",
    "category",
    "outcome",
  ];
  for (const name of names) {
    const value = filters[name];
    if (value !== null && value !== "") {
      query.set(name, value);
    }
  }
  return query;
}

/** One page of the records that match, newest first: those before `before` when given. */
export function listAuditRecords(
  filters: AuditFilters,
  before: number | null,
): Promise<AuditRecordPage> {
  const query = filterQuery(filters);
  if (before !== null) {
    query.set("before", String(before));
  }
  const text = query.toString();
  return api.get(`${base}/records${text === "" ? "" : `?${text}`}`);
}

export const getAuditRecord = (sequence: number) =>
  api.get<AuditRecord>(`${base}/records/${String(sequence)}`);

/** Where the browser downloads the records that match, as JSON Lines or CSV. */
export function auditExportUrl(
  filters: AuditFilters,
  format: AuditExportFormat,
): string {
  const query = filterQuery(filters);
  query.set("format", format);
  return `${base}/records/export?${query.toString()}`;
}

export const verifyIntegrity = () =>
  api.get<IntegrityReport>(`${base}/integrity`);

/** The keys of the Audit module's queries. */
export const auditKeys = {
  all: ["audit"] as const,
  records: (filters: AuditFilters) => ["audit", "records", filters] as const,
  record: (sequence: number) => ["audit", "record", sequence] as const,
};
