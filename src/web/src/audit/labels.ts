import type { AuditCategory, AuditOutcome } from "../api/audit";

// The recorded actions, as the reference lists them (docs/website/docs/reference,
// "Recorded actions"). A screen shows the label next to the raw name, never instead of
// it: the name is what the exports, the SIEM and the reference say.

/** The actions Grant records, grouped by module, with a label for people. */
export const actionGroups: {
  group: string;
  actions: Record<string, string>;
}[] = [
  {
    group: "Inventory",
    actions: {
      "inventory.environment.defined": "Environment defined",
      "inventory.environment.reclassified": "Environment reclassified",
      "inventory.database.registered": "Database registered",
      "inventory.database.edited": "Database edited",
      "inventory.database.moved": "Database moved",
      "inventory.database.owners-changed": "Owners changed",
      "inventory.database.profiles-changed": "Profiles changed",
      "inventory.database.retired": "Database retired",
      "inventory.database.connection-checked": "Connection checked",
    },
  },
  {
    group: "Access",
    actions: {
      "access.kind-policy.changed": "Environment kind's policy changed",
      "access.database-policy.changed": "Database policy changed",
      "access.database-policy.removed": "Database policy removed",
      "access.request.submitted": "Request submitted",
      "access.request.approved": "Request approved",
      "access.request.refused": "Request refused",
      "access.request.cancelled": "Request cancelled",
      "access.request.lapsed": "Request lapsed",
      "access.grant.expired": "Grant expired",
      "access.grant.relinquished": "Grant relinquished",
      "access.grant.revoked": "Grant revoked",
    },
  },
  {
    group: "Security",
    actions: {
      "security.session.signed-in": "Signed in",
      "security.session.sign-in-failed": "Sign-in failed",
      "security.session.signed-out": "Signed out",
      "security.session.ended": "Session ended",
      "security.call.refused": "Call refused",
    },
  },
  {
    group: "Audit",
    actions: {
      "audit.records.purged": "Records purged",
      "audit.level.set": "Audit level set",
    },
  },
  {
    group: "Reads",
    actions: {
      "inventory.api.read": "Inventory read",
      "access.api.read": "Access read",
      "identity.api.read": "People directory read",
      "audit.api.read": "Audit trail read",
    },
  },
];

const actionLabels: Record<string, string> = Object.assign(
  {},
  ...actionGroups.map((item) => item.actions),
) as Record<string, string>;

/** A label for people, or null for an action this version does not know. */
export function actionLabel(action: string): string | null {
  return actionLabels[action] ?? null;
}

export const categoryLabels: Record<AuditCategory, string> = {
  change: "Change",
  security: "Security",
  privileged: "Privileged use",
  read: "Read",
};

export const outcomeLabels: Record<
  AuditOutcome,
  { label: string; color: string }
> = {
  succeeded: { label: "Succeeded", color: "green" },
  failed: { label: "Failed", color: "orange" },
  refused: { label: "Refused", color: "red" },
};

/** What a target's type means, for people. */
export const targetLabels: Record<string, string> = {
  database: "Database",
  environment: "Environment",
  "environment-kind": "Environment kind",
  request: "Request",
  person: "Person",
};
