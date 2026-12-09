import type {
  GrantState,
  Policy,
  PolicySource,
  RequestEventKind,
  RequestStatus,
} from "../api/access";
import type { AccessProfile, EnvironmentKind } from "../api/inventory";
import { kindLabels } from "../inventory/labels";
import { describeDuration } from "./durations";

export const statusLabels: Record<
  RequestStatus,
  { label: string; color: string }
> = {
  pending: { label: "Pending", color: "yellow" },
  approved: { label: "Approved", color: "green" },
  refused: { label: "Refused", color: "red" },
  cancelled: { label: "Cancelled", color: "gray" },
  lapsed: { label: "Lapsed", color: "gray" },
};

export const grantStateLabels: Record<
  GrantState,
  { label: string; color: string }
> = {
  scheduled: { label: "Scheduled", color: "blue" },
  active: { label: "Active", color: "green" },
  expired: { label: "Expired", color: "gray" },
  relinquished: { label: "Relinquished", color: "gray" },
  revoked: { label: "Revoked", color: "red" },
};

export const eventLabels: Record<RequestEventKind, string> = {
  submitted: "Submitted",
  approved: "Approved",
  "approved-by-policy": "Approved by the policy",
  refused: "Refused",
  cancelled: "Cancelled",
  lapsed: "Lapsed",
  expired: "Expired",
  relinquished: "Relinquished",
  revoked: "Revoked",
};

/** Which policy decides a database's requests, for people: "The production policy". */
export function policyName(
  source: PolicySource,
  kind: EnvironmentKind,
): string {
  return source === "database"
    ? "The database's own policy"
    : `The ${kindLabels[kind].toLowerCase()} policy`;
}

/** How many approvals a policy asks, for people. */
export function describeApprovals(approvals: number): string {
  return approvals === 1
    ? "One owner approves"
    : `${String(approvals)} different owners approve`;
}

/** When a policy approves alone, for people. */
export function describeAutoApproval(policy: Policy): string {
  const auto = policy.autoApproval;
  if (auto === null) {
    return "Never";
  }
  return `${upToLabels[auto.upTo]}, up to ${describeDuration(auto.maxDuration)}`;
}

/** The profiles a policy approves alone, up to one of them. */
export const upToLabels: Record<AccessProfile, string> = {
  read: "Read",
  write: "Read or write",
  admin: "Any profile",
};
