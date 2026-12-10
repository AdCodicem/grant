import {
  Alert,
  Button,
  Card,
  Code,
  Group,
  Stack,
  Text,
  Title,
} from "@mantine/core";
import { useMutation } from "@tanstack/react-query";

import { verifyIntegrity, type IntegrityReport } from "../api/audit";
import { errorMessage } from "../api/client";

/**
 * Checks the hash chain on demand: the host recomputes every record's hash from the
 * chain's anchor (the genesis, or the last record purged) to the newest record.
 */
export function IntegrityCheck() {
  const check = useMutation({ mutationFn: verifyIntegrity });

  return (
    <Card withBorder>
      <Stack gap="sm">
        <Group justify="space-between" align="start">
          <Stack gap={2}>
            <Title order={2} size="h4">
              Integrity of the chain
            </Title>
            <Text size="sm" c="dimmed">
              Each record carries the hash of the one before it: recomputing
              them shows whether any record was altered, removed or moved.
            </Text>
          </Stack>
          <Button
            variant="default"
            loading={check.isPending}
            onClick={() => {
              check.mutate();
            }}
          >
            Check the integrity
          </Button>
        </Group>
        <div aria-live="polite">
          {check.isError && (
            <Alert color="red" title="The integrity could not be checked">
              {errorMessage(check.error)}
            </Alert>
          )}
          {check.isSuccess && <IntegrityResult report={check.data} />}
        </div>
      </Stack>
    </Card>
  );
}

function IntegrityResult({ report }: { report: IntegrityReport }) {
  const range =
    report.lastSequence === null
      ? "The chain holds no record yet."
      : `${String(report.checked)} records checked, from #${String(report.anchorSequence + 1)} to #${String(report.lastSequence)}.`;
  const anchor = (
    <Text size="sm">
      Anchor: #{report.anchorSequence},{" "}
      <Code style={{ wordBreak: "break-all" }}>{report.anchorHash}</Code>
    </Text>
  );
  if (report.intact) {
    return (
      <Alert color="green" title="The chain is intact">
        <Stack gap={4}>
          <Text size="sm">{range}</Text>
          {anchor}
        </Stack>
      </Alert>
    );
  }
  return (
    <Alert color="red" title="The chain is broken">
      <Stack gap={4}>
        <Text size="sm">
          It breaks at record #{report.firstBrokenSequence ?? "?"}: a record was
          altered, removed or put out of place there. {report.checked} records
          before it hold.
        </Text>
        {anchor}
      </Stack>
    </Alert>
  );
}
