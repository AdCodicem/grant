import type {
  AccessProfile,
  ConnectionCheckOutcome,
  DatabaseEngine,
  DatabaseHosting,
  EnvironmentKind,
} from "../api/inventory";

export const engineLabels: Record<DatabaseEngine, string> = {
  postgresql: "PostgreSQL",
  sqlserver: "SQL Server",
};

export const hostingLabels: Record<DatabaseHosting, string> = {
  "self-managed": "Self-managed",
  "amazon-rds": "Amazon RDS",
  azure: "Azure",
  "cloud-sql": "Cloud SQL",
};

export const kindLabels: Record<EnvironmentKind, string> = {
  production: "Production",
  "non-production": "Non-production",
};

export const profileLabels: Record<AccessProfile, string> = {
  read: "Read",
  write: "Write",
  admin: "Admin",
};

export const profileDescriptions: Record<AccessProfile, string> = {
  read: "Read every table and view.",
  write: "Read, plus insert, update and delete rows.",
  admin: "Write, plus create, alter and drop objects.",
};

/** The profiles in their order, from the narrowest. */
export const profileOrder: AccessProfile[] = ["read", "write", "admin"];

export const defaultPorts: Record<DatabaseEngine, number> = {
  postgresql: 5432,
  sqlserver: 1433,
};

export const outcomeLabels: Record<
  ConnectionCheckOutcome,
  { color: string; text: string }
> = {
  succeeded: {
    color: "green",
    text: "Grant reached the server, signed in and found a supported engine.",
  },
  "secret-not-configured": {
    color: "yellow",
    text: "The database names no secret: set one, then check again.",
  },
  "secret-missing": {
    color: "orange",
    text: "Grant's configuration holds no credential under this secret name.",
  },
  "secret-not-allowed": {
    color: "orange",
    text: "The secret does not name this host and port among its servers: Grant did not use it.",
  },
  unreachable: {
    color: "red",
    text: "No server answered at this host and port in time, or TLS failed (refused, or a certificate Grant could not validate).",
  },
  "authentication-failed": {
    color: "red",
    text: "The server refused Grant's credential.",
  },
  "catalog-unavailable": {
    color: "red",
    text: "The catalog does not exist, or Grant's account may not open it.",
  },
  "unsupported-server": {
    color: "orange",
    text: "The server runs another engine or a version Grant does not support, or asked Grant to sign in otherwise than with SCRAM.",
  },
  failed: { color: "red", text: "The check failed; Grant's logs say more." },
};

/** Select options from a label map. */
export function options<T extends string>(
  labels: Record<T, string>,
): { value: T; label: string }[] {
  return (Object.entries(labels) as [T, string][]).map(([value, label]) => ({
    value,
    label,
  }));
}
