import { Stack, Text, Title } from "@mantine/core";

import { AuditRecords } from "../audit/AuditRecords";
import { useSession } from "../session/useSession";

/** The signed-in user's own actions, as the audit trail recorded them. */
export function MyActivityPage() {
  const { user } = useSession();

  return (
    <Stack gap="md">
      <Title order={1}>My activity</Title>
      <Text c="dimmed">
        What you did in Grant, as the audit trail recorded it: sign-ins,
        requests, decisions, changes and refused calls.
      </Text>
      {user !== null && (
        <AuditRecords
          fixed={{ actor: user.subject }}
          label="Your actions, newest first"
        />
      )}
    </Stack>
  );
}
