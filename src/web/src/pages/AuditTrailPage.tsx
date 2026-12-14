import { Stack, Text, Title } from "@mantine/core";

import { AuditRecords } from "../audit/AuditRecords";
import { IntegrityCheck } from "../audit/IntegrityCheck";
import { useSession } from "../session/useSession";

/**
 * The audit trail: every record for auditors and inventory administrators, with the
 * integrity check; for everyone else their own actions and those about the databases they
 * own.
 */
export function AuditTrailPage() {
  const { readsWholeAuditTrail } = useSession();

  return (
    <Stack gap="md">
      <Title order={1}>Audit trail</Title>
      <Text c="dimmed">
        {readsWholeAuditTrail
          ? "Every action recorded in Grant, newest first."
          : "Your own actions and the actions about the databases you own, newest first."}
      </Text>
      {readsWholeAuditTrail && <IntegrityCheck />}
      <AuditRecords label="Audit records, newest first" />
    </Stack>
  );
}
