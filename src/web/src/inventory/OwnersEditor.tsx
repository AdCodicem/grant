import {
  Alert,
  Button,
  Card,
  Group,
  Stack,
  TagsInput,
  Text,
  Title,
} from "@mantine/core";
import { notifications } from "@mantine/notifications";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";

import { errorMessage, isStaleVersion } from "../api/client";
import {
  changeOwners,
  getDatabase,
  type DatabaseDetails,
} from "../api/inventory";
import { StaleVersionAlert } from "../components/StaleVersionAlert";

/** A database's owners; administrators replace them while the database is governed. */
export function OwnersEditor({
  database,
  editable,
}: {
  database: DatabaseDetails;
  editable: boolean;
}) {
  const queryClient = useQueryClient();
  const [editing, setEditing] = useState(false);
  const [users, setUsers] = useState(database.owners.users);
  const [groups, setGroups] = useState(database.owners.groups);
  // The version the change is made from: the database as it was when editing started.
  const [version, setVersion] = useState(database.version);
  const save = useMutation({
    mutationFn: () => changeOwners(database.id, version, { users, groups }),
    onSuccess: async () => {
      setEditing(false);
      await queryClient.invalidateQueries({
        queryKey: ["database", database.id],
      });
      await queryClient.invalidateQueries({ queryKey: ["databases"] });
      notifications.show({ color: "green", message: "The owners were saved." });
    },
  });
  const reload = useMutation({
    mutationFn: () =>
      queryClient.query({
        queryKey: ["database", database.id],
        queryFn: () => getDatabase(database.id),
        staleTime: 0,
      }),
    onSuccess: (latest) => {
      setUsers(latest.owners.users);
      setGroups(latest.owners.groups);
      setVersion(latest.version);
      save.reset();
    },
  });
  const none =
    database.owners.users.length + database.owners.groups.length === 0;

  return (
    <Card withBorder>
      <Stack gap="sm">
        <Group justify="space-between">
          <Title order={2} size="h4">
            Owners
          </Title>
          {editable && !editing && (
            <Button
              size="xs"
              variant="default"
              onClick={() => {
                setUsers(database.owners.users);
                setGroups(database.owners.groups);
                setVersion(database.version);
                save.reset();
                reload.reset();
                setEditing(true);
              }}
            >
              Change owners
            </Button>
          )}
        </Group>
        {!editing && none && (
          <Text c="orange">
            No owner: nobody can request this database until it has one.
          </Text>
        )}
        {!editing && !none && (
          <>
            <Text>
              <Text span c="dimmed">
                Users:{" "}
              </Text>
              {database.owners.users.join(", ") || "none"}
            </Text>
            <Text>
              <Text span c="dimmed">
                Groups:{" "}
              </Text>
              {database.owners.groups.join(", ") || "none"}
            </Text>
          </>
        )}
        {editing && (
          <>
            <TagsInput
              label="Owner users"
              description="OpenID Connect subjects (sub)."
              value={users}
              onChange={setUsers}
            />
            <TagsInput
              label="Owner groups"
              description="As the identity provider's groups claim names them."
              value={groups}
              onChange={setGroups}
            />
            {save.isError && isStaleVersion(save.error) && (
              <StaleVersionAlert
                title="Someone else changed this database"
                reloadLabel="Reload the latest owners"
                reloading={reload.isPending}
                onReload={() => {
                  reload.mutate();
                }}
              >
                It changed since you started editing the owners, so they were
                not saved. Your list is still above: reload the latest owners,
                then make your change again.
              </StaleVersionAlert>
            )}
            {save.isError && !isStaleVersion(save.error) && (
              <Alert color="red">{errorMessage(save.error)}</Alert>
            )}
            {reload.isError && (
              <Alert color="red">{errorMessage(reload.error)}</Alert>
            )}
            <Group>
              <Button
                size="xs"
                loading={save.isPending}
                onClick={() => {
                  save.mutate();
                }}
              >
                Save owners
              </Button>
              <Button
                size="xs"
                variant="default"
                onClick={() => {
                  setEditing(false);
                }}
              >
                Cancel
              </Button>
            </Group>
          </>
        )}
      </Stack>
    </Card>
  );
}
