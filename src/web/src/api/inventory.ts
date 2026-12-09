import { api } from "./client";

// The inventory's HTTP contract (docs/website/docs/reference): enumerations travel as
// lowercase names, absent values as null. Every resource that can be changed carries its
// version, which a change sends back in If-Match.

export type DatabaseEngine = "postgresql" | "sqlserver";
export type EnvironmentKind = "production" | "non-production";
export type DatabaseHosting =
  "self-managed" | "amazon-rds" | "azure" | "cloud-sql";
export type DatabaseStatus = "active" | "retired";
/** Ordered: each profile allows everything the one before it allows. */
export type AccessProfile = "read" | "write" | "admin";
export type ConnectionCheckOutcome =
  | "succeeded"
  | "secret-not-configured"
  | "secret-missing"
  | "secret-not-allowed"
  | "unreachable"
  | "authentication-failed"
  | "catalog-unavailable"
  | "unsupported-server"
  | "failed";

export interface Owners {
  users: string[];
  groups: string[];
}

export interface Environment {
  name: string;
  kind: EnvironmentKind;
  version: string;
}

export interface DatabaseSummary {
  id: string;
  name: string;
  engine: DatabaseEngine;
  environment: string;
  environmentKind: EnvironmentKind;
  hosting: DatabaseHosting;
  owners: Owners;
  profiles: AccessProfile[];
  retiredAt: string | null;
  version: string;
}

export interface DatabaseDetails extends DatabaseSummary {
  host: string;
  port: number;
  catalog: string;
  connectionSecret: string | null;
  createdBy: string;
  createdAt: string;
  modifiedBy: string;
  modifiedAt: string;
}

/** What an administrator edits: every attribute but the engine, the owners and the profiles. */
export interface DatabaseAttributes {
  name: string;
  environment: string;
  hosting: DatabaseHosting;
  host: string;
  port: number;
  catalog: string;
  connectionSecret: string | null;
}

export interface DatabaseRegistration extends DatabaseAttributes {
  engine: DatabaseEngine;
  owners: Owners;
  profiles: AccessProfile[];
}

export interface ConnectionCheckResult {
  outcome: ConnectionCheckOutcome;
  serverVersion: string | null;
  checkedAt: string;
}

export interface DatabaseFilters {
  status: DatabaseStatus;
  environment: string | null;
  kind: EnvironmentKind | null;
}

const base = "/api/inventory";
const database = (id: string) => `${base}/databases/${encodeURIComponent(id)}`;

export function listDatabases(
  filters: DatabaseFilters,
): Promise<DatabaseSummary[]> {
  const query = new URLSearchParams({ status: filters.status });
  if (filters.environment !== null) {
    query.set("environment", filters.environment);
  }
  if (filters.kind !== null) {
    query.set("kind", filters.kind);
  }
  return api.get(`${base}/databases?${query.toString()}`);
}

export const getDatabase = (id: string) =>
  api.get<DatabaseDetails>(database(id));

export const registerDatabase = (registration: DatabaseRegistration) =>
  api.post<{ id: string }>(`${base}/databases`, registration);

export const editDatabase = (
  id: string,
  version: string,
  attributes: DatabaseAttributes,
) => api.put<{ version: string }>(database(id), attributes, version);

export const changeOwners = (id: string, version: string, owners: Owners) =>
  api.put<Owners & { version: string }>(
    `${database(id)}/owners`,
    owners,
    version,
  );

export const changeProfiles = (
  id: string,
  version: string,
  profiles: AccessProfile[],
) =>
  api.put<{ profiles: AccessProfile[]; version: string }>(
    `${database(id)}/profiles`,
    { profiles },
    version,
  );

export const retireDatabase = (id: string, version: string) =>
  api.post<{ retiredAt: string; version: string }>(
    `${database(id)}/retire`,
    undefined,
    version,
  );

export const checkConnection = (id: string) =>
  api.post<ConnectionCheckResult>(`${database(id)}/connection-check`);

export const listEnvironments = () =>
  api.get<Environment[]>(`${base}/environments`);

/** Defines an environment (no version), or changes the kind of one from the version read. */
export const defineEnvironment = (
  name: string,
  kind: EnvironmentKind,
  version: string | null,
) =>
  api.put<Environment>(
    `${base}/environments/${encodeURIComponent(name)}`,
    { kind },
    version,
  );
