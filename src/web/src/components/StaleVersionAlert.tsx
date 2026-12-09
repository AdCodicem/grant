import { Alert, Button, Stack, Text } from "@mantine/core";
import type { ReactNode } from "react";

/**
 * Says that someone else changed what the user was changing, so nothing was saved, and offers to
 * read the latest version. What the user typed stays where it is until they reload.
 */
export function StaleVersionAlert({
  title,
  children,
  reloadLabel = "Reload the latest version",
  reloading,
  onReload,
}: {
  title: string;
  children: ReactNode;
  reloadLabel?: string;
  reloading: boolean;
  onReload: () => void;
}) {
  return (
    <Alert color="yellow" title={title}>
      <Stack gap="xs" align="start">
        <Text size="sm">{children}</Text>
        <Button
          size="xs"
          variant="light"
          color="yellow"
          loading={reloading}
          onClick={onReload}
        >
          {reloadLabel}
        </Button>
      </Stack>
    </Alert>
  );
}
