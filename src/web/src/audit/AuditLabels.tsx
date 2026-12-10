import { Anchor, Badge, Code, Stack, Text } from "@mantine/core";
import { Link } from "react-router";

import type { AuditOutcome, AuditTarget } from "../api/audit";
import { actionLabel, outcomeLabels, targetLabels } from "./labels";

/** An action by its label, its raw name under it; the raw name alone when unknown. */
export function ActionName({
  action,
  to,
}: {
  action: string;
  /** Where the label leads, when it is a link. */
  to?: string;
}) {
  const label = actionLabel(action) ?? action;
  return (
    <Stack gap={2}>
      {to === undefined ? (
        <Text component="span">{label}</Text>
      ) : (
        <Anchor component={Link} to={to}>
          {label}
        </Anchor>
      )}
      {label !== action && (
        <Code style={{ alignSelf: "flex-start" }}>{action}</Code>
      )}
    </Stack>
  );
}

export function OutcomeBadge({ outcome }: { outcome: AuditOutcome }) {
  const { label, color } = outcomeLabels[outcome];
  return (
    <Badge color={color} variant="light">
      {label}
    </Badge>
  );
}

/** What a record concerns: a database or a request links to its page. */
export function TargetName({
  target,
  databaseNames,
}: {
  target: AuditTarget;
  databaseNames: ReadonlyMap<string, string>;
}) {
  const type = targetLabels[target.type] ?? target.type;
  if (target.type === "database") {
    return (
      <span>
        {type}{" "}
        <Anchor component={Link} to={`/databases/${target.id}`}>
          {databaseNames.get(target.id) ?? target.id}
        </Anchor>
      </span>
    );
  }
  if (target.type === "request") {
    return (
      <span>
        <Anchor component={Link} to={`/requests/${target.id}`}>
          {type}
        </Anchor>
      </span>
    );
  }
  return (
    <span>
      {type} <Text span>{target.id}</Text>
    </span>
  );
}
