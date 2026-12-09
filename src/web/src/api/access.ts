import { api } from "./client";
import type { AccessProfile, EnvironmentKind } from "./inventory";

// The Access module's HTTP contract (docs/website/docs/reference): enumerations travel
// as lowercase names, durations as .NET constant TimeSpan strings ("08:00:00",
// "7.00:00:00"), instants as ISO 8601 strings, absent values as null.

export type RequestStatus =
  "pending" | "approved" | "refused" | "cancelled" | "lapsed";
export type GrantState =
  "scheduled" | "active" | "expired" | "relinquished" | "revoked";
export type RequestAction =
  "approve" | "refuse" | "cancel" | "relinquish" | "revoke";
export type RequestEventKind =
  | "submitted"
  | "approved"
  | "approved-by-policy"
  | "refused"
  | "cancelled"
  | "lapsed"
  | "expired"
  | "relinquished"
  | "revoked";
export type PolicySource = "environment-kind" | "database";

/** Up to which profile and for how long a policy approves a request alone. */
export interface AutoApproval {
  upTo: AccessProfile;
  maxDuration: string;
}

/** How a request is decided: what a change of policy sends. */
export interface Policy {
  approvals: number;
  maxDuration: string;
  /** Null for never. */
  autoApproval: AutoApproval | null;
}

export interface KindPolicy extends Policy {
  kind: EnvironmentKind;
  /** Whether it is Grant's default, never changed. */
  isDefault: boolean;
  /** To send back in `If-Match`; null while it is the default. */
  version: string | null;
  modifiedBy: string | null;
  modifiedAt: string | null;
}

export interface DatabasePolicy extends Policy {
  databaseId: string;
  environmentKind: EnvironmentKind;
  source: PolicySource;
  /** The version of the database's own policy; null when it follows its kind. */
  version: string | null;
  modifiedBy: string | null;
  modifiedAt: string | null;
}

export interface RequestDatabase {
  id: string;
  name: string;
  environmentKind: EnvironmentKind;
}

/** The policy a request was judged by, fixed at submission. */
export interface RequestPolicy extends Policy {
  source: PolicySource;
}

export interface AccessGrant {
  state: GrantState;
  start: string;
  end: string;
  /** When it ended early (relinquished, revoked) or was recorded as expired. */
  closedAt: string | null;
}

export interface RequestEvent {
  kind: RequestEventKind;
  /** Null when Grant did it (a policy, a lapse, an expiry). */
  actor: string | null;
  at: string;
  comment: string | null;
}

export interface AccessRequest {
  id: string;
  database: RequestDatabase;
  requester: string;
  profile: AccessProfile;
  duration: string;
  reason: string;
  /** The scheduled start, or null for at approval. */
  start: string | null;
  submittedAt: string;
  lapsesAt: string;
  status: RequestStatus;
  policy: RequestPolicy;
  approvalsReceived: number;
  grant: AccessGrant | null;
  /** What the caller may do to it now. */
  actions: RequestAction[];
  history: RequestEvent[];
  version: string;
}

export interface RequestSubmission {
  databaseId: string;
  profile: AccessProfile;
  duration: string;
  reason: string;
  /** Up to 30 days ahead, or null for at approval. */
  start: string | null;
}

const base = "/api/access";
const request = (id: string) => `${base}/requests/${encodeURIComponent(id)}`;
const database = (id: string) => `${base}/databases/${encodeURIComponent(id)}`;

// Policies

export const listKindPolicies = () => api.get<KindPolicy[]>(`${base}/policies`);

export const changeKindPolicy = (
  kind: EnvironmentKind,
  policy: Policy,
  version: string | null,
) =>
  api.put<KindPolicy>(
    `${base}/policies/${encodeURIComponent(kind)}`,
    policy,
    version,
  );

export const getDatabasePolicy = (id: string) =>
  api.get<DatabasePolicy>(`${database(id)}/policy`);

export const changeDatabasePolicy = (
  id: string,
  policy: Policy,
  version: string | null,
) => api.put<DatabasePolicy>(`${database(id)}/policy`, policy, version);

export const removeDatabasePolicy = (id: string, version: string | null) =>
  api.delete<DatabasePolicy>(`${database(id)}/policy`, version);

// Requests and grants

export const submitRequest = (submission: RequestSubmission) =>
  api.post<AccessRequest>(`${base}/requests`, submission);

export const listMyRequests = () =>
  api.get<AccessRequest[]>(`${base}/requests`);

export const getRequest = (id: string) => api.get<AccessRequest>(request(id));

export const approveRequest = (id: string, comment: string | null) =>
  api.post<AccessRequest>(`${request(id)}/approve`, { comment });

export const refuseRequest = (id: string, comment: string) =>
  api.post<AccessRequest>(`${request(id)}/refuse`, { comment });

export const cancelRequest = (id: string) =>
  api.post<AccessRequest>(`${request(id)}/cancel`);

export const relinquishGrant = (id: string) =>
  api.post<AccessRequest>(`${request(id)}/relinquish`);

export const revokeGrant = (id: string, reason: string) =>
  api.post<AccessRequest>(`${request(id)}/revoke`, { reason });

export const listApprovals = () =>
  api.get<AccessRequest[]>(`${base}/approvals`);

export const listDatabaseGrants = (id: string) =>
  api.get<AccessRequest[]>(`${database(id)}/grants`);

/** The keys of the Access module's queries: invalidating `accessKeys.all` refreshes them all. */
export const accessKeys = {
  all: ["access"] as const,
  kindPolicies: ["access", "kind-policies"] as const,
  databasePolicy: (id: string) => ["access", "database-policy", id] as const,
  databaseGrants: (id: string) => ["access", "database-grants", id] as const,
  myRequests: ["access", "my-requests"] as const,
  approvals: ["access", "approvals"] as const,
  request: (id: string) => ["access", "request", id] as const,
};
