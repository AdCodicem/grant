import { Badge } from "@mantine/core";

import type { EnvironmentKind } from "../api/inventory";
import { kindLabels } from "./labels";

export function KindBadge({ kind }: { kind: EnvironmentKind }) {
  return (
    <Badge color={kind === "production" ? "red" : "blue"} variant="light">
      {kindLabels[kind]}
    </Badge>
  );
}
