import {
  Alert,
  Badge,
  Button,
  Card,
  Checkbox,
  Group,
  Stack,
  Text,
  Title,
} from "@mantine/core";
import { notifications } from "@mantine/notifications";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";

import { errorMessage, isStaleVersion } from "../api/client";
import {
  changeProfiles,
  getDatabase,
  type AccessProfile,
  type DatabaseDetails,
} from "../api/inventory";
import { StaleVersionAlert } from "../components/StaleVersionAlert";
import { profileDescriptions, profileLabels, profileOrder } from "./labels";

/** The access profiles a database offers; administrators replace them while it is governed. */
export function ProfilesEditor({
  database,
  editable,
}: {
  database: DatabaseDetails;
  editable: boolean;
}) {
  const queryClient = useQueryClient();
  const [editing, setEditing] = useState(false);
  const [profiles, setProfiles] = useState<string[]>(database.profiles);
  // The version the change is made from: the database as it was when editing started.
  const [version, setVersion] = useState(database.version);
  const save = useMutation({
    mutationFn: () =>
      changeProfiles(
        database.id,
        version,
        profileOrder.filter((profile) => profiles.includes(profile)),
      ),
    onSuccess: async () => {
      setEditing(false);
      await queryClient.invalidateQueries({
        queryKey: ["database", database.id],
      });
      await queryClient.invalidateQueries({ queryKey: ["databases"] });
      notifications.show({
        color: "green",
        message: "The profiles were saved.",
      });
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
      setProfiles(latest.profiles);
      setVersion(latest.version);
      save.reset();
    },
  });

  return (
    <Card withBorder>
      <Stack gap="sm">
        <Group justify="space-between">
          <Title order={2} size="h4">
            Access profiles
          </Title>
          {editable && !editing && (
            <Button
              size="xs"
              variant="default"
              onClick={() => {
                setProfiles(database.profiles);
                setVersion(database.version);
                save.reset();
                reload.reset();
                setEditing(true);
              }}
            >
              Change profiles
            </Button>
          )}
        </Group>
        {!editing && (
          <Stack gap={4}>
            {database.profiles.map((profile: AccessProfile) => (
              <Group key={profile} gap="xs">
                <Badge variant="light">{profileLabels[profile]}</Badge>
                <Text size="sm" c="dimmed">
                  {profileDescriptions[profile]}
                </Text>
              </Group>
            ))}
          </Stack>
        )}
        {editing && (
          <>
            <Checkbox.Group
              label="Profiles people may request"
              value={profiles}
              onChange={setProfiles}
              error={
                profiles.length === 0 ? "Offer at least one profile." : null
              }
            >
              <Stack gap={6} mt={6}>
                {profileOrder.map((profile) => (
                  <Checkbox
                    key={profile}
                    value={profile}
                    label={profileLabels[profile]}
                    description={profileDescriptions[profile]}
                  />
                ))}
              </Stack>
            </Checkbox.Group>
            {save.isError && isStaleVersion(save.error) && (
              <StaleVersionAlert
                title="Someone else changed this database"
                reloadLabel="Reload the latest profiles"
                reloading={reload.isPending}
                onReload={() => {
                  reload.mutate();
                }}
              >
                It changed since you started editing the profiles, so they were
                not saved. Your choice is still above: reload the latest
                profiles, then make your change again.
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
                disabled={profiles.length === 0}
                onClick={() => {
                  save.mutate();
                }}
              >
                Save profiles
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
