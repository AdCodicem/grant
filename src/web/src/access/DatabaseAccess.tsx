import {
  Alert,
  Anchor,
  Badge,
  Button,
  Card,
  Group,
  Loader,
  Modal,
  Stack,
  Table,
  Text,
  Title,
} from "@mantine/core";
import { notifications } from "@mantine/notifications";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { Link } from "react-router";

import {
  accessKeys,
  changeDatabasePolicy,
  getDatabasePolicy,
  listDatabaseGrants,
  removeDatabasePolicy,
  type DatabasePolicy,
  type Policy,
} from "../api/access";
import { ApiError, errorMessage, isStaleVersion } from "../api/client";
import type { DatabaseDetails } from "../api/inventory";
import { StaleVersionAlert } from "../components/StaleVersionAlert";
import { formatInstant, formatWindow } from "../format";
import { profileLabels } from "../inventory/labels";
import { PersonName } from "../people/PersonName";
import { usePeople } from "../people/usePeople";
import { PolicyForm } from "./PolicyForm";
import { PolicySummary } from "./PolicySummary";
import { RequestActions } from "./RequestActions";
import { RequestStateBadge } from "./RequestStateBadge";
import { policyName } from "./labels";

/**
 * A database's access: the policy that decides its requests, which its owners and
 * inventory administrators edit, and its open grants, which they revoke.
 */
export function DatabaseAccess({
  database,
  mayManage,
}: {
  database: DatabaseDetails;
  /** Whether the session names an owner or an administrator; the host decides each call. */
  mayManage: boolean;
}) {
  return (
    <>
      <PolicyCard
        database={database}
        editable={mayManage && database.retiredAt === null}
      />
      {mayManage && <GrantsCard database={database} />}
    </>
  );
}

function PolicyCard({
  database,
  editable,
}: {
  database: DatabaseDetails;
  editable: boolean;
}) {
  const queryClient = useQueryClient();
  const key = accessKeys.databasePolicy(database.id);
  const policy = useQuery({
    queryKey: key,
    queryFn: () => getDatabasePolicy(database.id),
  });
  const [editing, setEditing] = useState(false);
  const save = useMutation({
    mutationFn: ({ next, version }: { next: Policy; version: string | null }) =>
      changeDatabasePolicy(database.id, next, version),
    onSuccess: async (saved) => {
      setEditing(false);
      queryClient.setQueryData(key, saved);
      await queryClient.invalidateQueries({ queryKey: key });
      notifications.show({ color: "green", message: "The policy was saved." });
    },
  });
  const reload = useMutation({
    mutationFn: () =>
      queryClient.query({
        queryKey: key,
        queryFn: () => getDatabasePolicy(database.id),
        staleTime: 0,
      }),
    onSuccess: () => {
      save.reset();
    },
  });

  return (
    <Card withBorder>
      <Stack gap="sm">
        <Group justify="space-between">
          <Title order={2} size="h4">
            Approval policy
          </Title>
          {editable && policy.isSuccess && !editing && (
            <Group gap="xs">
              <Button
                size="xs"
                variant="default"
                onClick={() => {
                  save.reset();
                  reload.reset();
                  setEditing(true);
                }}
              >
                Change the policy
              </Button>
              {policy.data.source === "database" && (
                <RemovePolicyButton database={database} policy={policy.data} />
              )}
            </Group>
          )}
        </Group>
        {policy.isPending && (
          <Loader size="sm" aria-label="Loading the policy" />
        )}
        {policy.isError && (
          <Alert color="red">{errorMessage(policy.error)}</Alert>
        )}
        {policy.isSuccess && (
          <>
            <Group gap="xs">
              <Badge
                variant="light"
                tt="none"
                color={policy.data.source === "database" ? "grape" : "gray"}
              >
                {policyName(policy.data.source, policy.data.environmentKind)}
              </Badge>
              {policy.data.source === "database" &&
                policy.data.modifiedAt !== null && (
                  <Text size="sm" c="dimmed">
                    Changed {formatInstant(policy.data.modifiedAt)}
                  </Text>
                )}
            </Group>
            {!editing && <PolicySummary policy={policy.data} />}
            {editing && (
              <PolicyForm
                key={policy.data.version ?? "kind"}
                policy={policy.data}
                what="this database's policy"
                saving={save.isPending}
                error={save.error}
                onSave={(next) => {
                  save.mutate({ next, version: policy.data.version });
                }}
                onCancel={() => {
                  setEditing(false);
                }}
                reloading={reload.isPending}
                reloadError={reload.error}
                onReload={() => {
                  reload.mutate();
                }}
              />
            )}
          </>
        )}
      </Stack>
    </Card>
  );
}

function RemovePolicyButton({
  database,
  policy,
}: {
  database: DatabaseDetails;
  policy: DatabasePolicy;
}) {
  const queryClient = useQueryClient();
  const key = accessKeys.databasePolicy(database.id);
  const [opened, setOpened] = useState(false);
  const remove = useMutation({
    mutationFn: () => removeDatabasePolicy(database.id, policy.version),
    onSuccess: async (kindPolicy) => {
      setOpened(false);
      queryClient.setQueryData(key, kindPolicy);
      await queryClient.invalidateQueries({ queryKey: key });
      notifications.show({
        color: "green",
        message: "The database follows its environment kind's policy again.",
      });
    },
  });
  const reload = useMutation({
    mutationFn: () =>
      queryClient.query({
        queryKey: key,
        queryFn: () => getDatabasePolicy(database.id),
        staleTime: 0,
      }),
    onSuccess: () => {
      remove.reset();
    },
  });
  const close = () => {
    setOpened(false);
  };

  return (
    <>
      <Button
        size="xs"
        color="red"
        variant="light"
        onClick={() => {
          remove.reset();
          reload.reset();
          setOpened(true);
        }}
      >
        Remove its own policy
      </Button>
      <Modal opened={opened} onClose={close} title="Remove its own policy?">
        <Stack>
          <Text size="sm">
            {database.name} will follow its environment kind's policy again.
            Requests already made keep the policy they were judged by.
          </Text>
          {remove.isError && isStaleVersion(remove.error) && (
            <StaleVersionAlert
              title="Someone else changed this database's policy"
              reloadLabel="Reload the latest policy"
              reloading={reload.isPending}
              onReload={() => {
                reload.mutate();
              }}
            >
              It changed since this page read it, so it was not removed. Reload
              the latest policy, check it, then remove it if you still mean to.
            </StaleVersionAlert>
          )}
          {remove.isError && !isStaleVersion(remove.error) && (
            <Alert color="red">{errorMessage(remove.error)}</Alert>
          )}
          {reload.isError && (
            <Alert color="red">{errorMessage(reload.error)}</Alert>
          )}
          <Group justify="end">
            <Button variant="default" onClick={close}>
              Back
            </Button>
            <Button
              color="red"
              loading={remove.isPending}
              onClick={() => {
                remove.mutate();
              }}
            >
              Remove
            </Button>
          </Group>
        </Stack>
      </Modal>
    </>
  );
}

function GrantsCard({ database }: { database: DatabaseDetails }) {
  const grants = useQuery({
    queryKey: accessKeys.databaseGrants(database.id),
    queryFn: () => listDatabaseGrants(database.id),
  });
  const people = usePeople((grants.data ?? []).map((grant) => grant.requester));

  // Only owners and inventory administrators read a database's grants: anyone else
  // gets a 403 or a 404, and sees nothing of them.
  if (
    grants.isError &&
    grants.error instanceof ApiError &&
    (grants.error.status === 403 || grants.error.status === 404)
  ) {
    return null;
  }

  return (
    <Card withBorder>
      <Stack gap="sm">
        <Title order={2} size="h4">
          Open grants
        </Title>
        {grants.isPending && (
          <Loader size="sm" aria-label="Loading the grants" />
        )}
        {grants.isError && (
          <Alert color="red">{errorMessage(grants.error)}</Alert>
        )}
        {grants.isSuccess && grants.data.length === 0 && (
          <Text c="dimmed" size="sm">
            No scheduled or active grant.
          </Text>
        )}
        {grants.isSuccess && grants.data.length > 0 && (
          <Table>
            <Table.Thead>
              <Table.Tr>
                <Table.Th>Who</Table.Th>
                <Table.Th>Profile</Table.Th>
                <Table.Th>State</Table.Th>
                <Table.Th>Window</Table.Th>
                <Table.Th>Reason</Table.Th>
                <Table.Th />
              </Table.Tr>
            </Table.Thead>
            <Table.Tbody>
              {grants.data.map((grant) => (
                <Table.Tr key={grant.id}>
                  <Table.Td>
                    <Anchor component={Link} to={`/requests/${grant.id}`}>
                      <PersonName
                        subject={grant.requester}
                        person={people.get(grant.requester)}
                      />
                    </Anchor>
                  </Table.Td>
                  <Table.Td>{profileLabels[grant.profile]}</Table.Td>
                  <Table.Td>
                    <RequestStateBadge request={grant} />
                  </Table.Td>
                  <Table.Td>
                    {grant.grant !== null &&
                      formatWindow(grant.grant.start, grant.grant.end)}
                  </Table.Td>
                  <Table.Td>{grant.reason}</Table.Td>
                  <Table.Td>
                    <RequestActions
                      request={grant}
                      only={["revoke"]}
                      size="xs"
                    />
                  </Table.Td>
                </Table.Tr>
              ))}
            </Table.Tbody>
          </Table>
        )}
      </Stack>
    </Card>
  );
}
