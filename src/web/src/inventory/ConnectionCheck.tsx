import { Alert, Button, Card, Group, Stack, Text, Title } from "@mantine/core";
import { useMutation } from "@tanstack/react-query";

import { errorMessage } from "../api/client";
import { checkConnection } from "../api/inventory";
import { outcomeLabels } from "./labels";

/** Checks whether Grant reaches the database's server with its secret; shows an outcome, never the server's error. */
export function ConnectionCheck({ databaseId }: { databaseId: string }) {
  const check = useMutation({ mutationFn: () => checkConnection(databaseId) });
  const result = check.data;

  return (
    <Card withBorder>
      <Stack gap="sm">
        <Group justify="space-between">
          <Title order={2} size="h4">
            Connection
          </Title>
          <Button
            size="xs"
            variant="default"
            loading={check.isPending}
            onClick={() => {
              check.mutate();
            }}
          >
            Check the connection
          </Button>
        </Group>
        {result === undefined && !check.isError && (
          <Text c="dimmed" size="sm">
            Grant connects with the credential the connection secret holds,
            signs in, opens the catalog and reads the version.
          </Text>
        )}
        {result !== undefined && (
          <Alert
            color={outcomeLabels[result.outcome].color}
            title={
              result.outcome === "succeeded" ? "Connected" : "Not connected"
            }
          >
            <Text size="sm">{outcomeLabels[result.outcome].text}</Text>
            {result.serverVersion !== null && (
              <Text size="sm">Server version: {result.serverVersion}</Text>
            )}
            <Text size="xs" c="dimmed">
              Checked {new Date(result.checkedAt).toLocaleString()}
            </Text>
          </Alert>
        )}
        {check.isError && (
          <Alert color="red">{errorMessage(check.error)}</Alert>
        )}
      </Stack>
    </Card>
  );
}
