import { Badge } from "@mantine/core";

import type { AccessRequest } from "../api/access";
import { grantStateLabels, statusLabels } from "./labels";

/** Where a request stands: its status, or its grant's state once approved. */
export function RequestStateBadge({ request }: { request: AccessRequest }) {
  const { label, color } =
    request.grant === null
      ? statusLabels[request.status]
      : grantStateLabels[request.grant.state];
  return (
    <Badge color={color} variant="light">
      {label}
    </Badge>
  );
}
