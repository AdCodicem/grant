import {
  Alert,
  Badge,
  Button,
  Card,
  Group,
  Loader,
  Modal,
  SimpleGrid,
  Stack,
  Tabs,
  Text,
  Title,
} from "@mantine/core";
import { useDisclosure } from "@mantine/hooks";
import { notifications } from "@mantine/notifications";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { Link, useParams, useSearchParams } from "react-router";

import { DatabaseAccess } from "../access/DatabaseAccess";
import { RequestAccessForm } from "../access/RequestAccessForm";
import { ApiError, errorMessage, isStaleVersion } from "../api/client";
import { AuditRecords } from "../audit/AuditRecords";
import {
  getDatabase,
  retireDatabase,
  type DatabaseDetails,
} from "../api/inventory";
import type { SessionUser } from "../api/session";
import { Field } from "../components/Field";
import { StaleVersionAlert } from "../components/StaleVersionAlert";
import { formatInstant } from "../format";
import { ConnectionCheck } from "../inventory/ConnectionCheck";
import { KindBadge } from "../inventory/KindBadge";
import { engineLabels, hostingLabels } from "../inventory/labels";
import { OwnersEditor } from "../inventory/OwnersEditor";
import { ProfilesEditor } from "../inventory/ProfilesEditor";
import { useSession } from "../session/useSession";

/**
 * One database: its attributes, owners, profiles and access policy; requesting access to
 * it; for its owners and administrators, its open grants and what they can change; and its
 * history in the audit trail, as much of it as the user may read.
 */
export function DatabasePage() {
  const { id = "" } = useParams();
  const database = useQuery({
    queryKey: ["database", id],
    queryFn: () => getDatabase(id),
  });

  if (database.isPending) {
    return <Loader aria-label="Loading the database" />;
  }
  if (database.isError) {
    const notFound =
      database.error instanceof ApiError && database.error.status === 404;
    return (
      <Alert
        color={notFound ? "yellow" : "red"}
        title={notFound ? "No such database" : "The database could not be read"}
      >
        {notFound
          ? "It does not exist, or it is not one you could request."
          : errorMessage(database.error)}
      </Alert>
    );
  }
  return <DatabaseView database={database.data} />;
}

function DatabaseView({ database }: { database: DatabaseDetails }) {
  const { user, isInventoryAdministrator, readsWholeAuditTrail } = useSession();
  const retired = database.retiredAt !== null;
  const canChange = isInventoryAdministrator && !retired;
  const mayManageAccess = isInventoryAdministrator || owns(user, database);
  // A database without an owner cannot be requested: no one could approve it.
  const requestable =
    !retired &&
    database.owners.users.length + database.owners.groups.length > 0;
  const [params, setParams] = useSearchParams();
  const tab = params.get("tab") === "history" ? "history" : "overview";

  return (
    <Stack gap="md" maw={960}>
      <Group justify="space-between" align="start">
        <Stack gap={4}>
          <Group gap="xs">
            <Title order={1}>{database.name}</Title>
            {retired && (
              <Badge color="gray" size="lg">
                Retired
              </Badge>
            )}
          </Group>
          <Group gap="xs">
            <Text c="dimmed">
              {engineLabels[database.engine]} · {database.environment}
            </Text>
            <KindBadge kind={database.environmentKind} />
          </Group>
        </Stack>
        <Group>
          {requestable && (
            <RequestAccessButton
              database={database}
              mayChangePolicy={mayManageAccess}
            />
          )}
          {canChange && (
            <>
              <Button
                variant="default"
                component={Link}
                to={`/databases/${database.id}/edit`}
              >
                Edit
              </Button>
              <RetireButton database={database} />
            </>
          )}
        </Group>
      </Group>

      {database.retiredAt !== null && (
        <Alert color="gray" title="Retired">
          Retired on {formatInstant(database.retiredAt)}. It accepts no change
          and no new request; its history stays for the audit trail.
        </Alert>
      )}

      <Tabs
        value={tab}
        keepMounted={false}
        onChange={(value) => {
          // The filters of one tab mean nothing on the other: switching starts it over.
          setParams(value === "history" ? { tab: "history" } : {}, {
            replace: true,
          });
        }}
      >
        <Tabs.List>
          <Tabs.Tab value="overview">Overview</Tabs.Tab>
          <Tabs.Tab value="history">History</Tabs.Tab>
        </Tabs.List>

        <Tabs.Panel value="overview" pt="md">
          <Stack gap="md">
            <Card withBorder>
              <SimpleGrid cols={{ base: 1, sm: 2 }} spacing="sm">
                <Field label="Host">{database.host}</Field>
                <Field label="Port">{database.port}</Field>
                <Field label="Catalog">{database.catalog}</Field>
                <Field label="Hosting">{hostingLabels[database.hosting]}</Field>
                <Field label="Connection secret">
                  {database.connectionSecret ?? <Text c="orange">None</Text>}
                </Field>
                <Field label="Registered">
                  {formatInstant(database.createdAt)} by {database.createdBy}
                </Field>
                <Field label="Last changed">
                  {formatInstant(database.modifiedAt)} by {database.modifiedBy}
                </Field>
              </SimpleGrid>
            </Card>

            <OwnersEditor database={database} editable={canChange} />

            <ProfilesEditor database={database} editable={canChange} />

            <DatabaseAccess database={database} mayManage={mayManageAccess} />

            {canChange && <ConnectionCheck databaseId={database.id} />}
          </Stack>
        </Tabs.Panel>

        <Tabs.Panel value="history" pt="md">
          <Stack gap="md">
            <Text c="dimmed">
              {mayManageAccess || readsWholeAuditTrail
                ? "What was done to this database and its access, newest first."
                : "Your own actions about this database, newest first."}
            </Text>
            <AuditRecords
              fixed={{ database: database.id }}
              label={`History of ${database.name}, newest first`}
            />
          </Stack>
        </Tabs.Panel>
      </Tabs>
    </Stack>
  );
}

/** Whether the session names an owner of the database, as a user or through a group. */
function owns(user: SessionUser | null, database: DatabaseDetails): boolean {
  return (
    user !== null &&
    (database.owners.users.includes(user.subject) ||
      database.owners.groups.some((group) => user.groups.includes(group)))
  );
}

function RequestAccessButton({
  database,
  mayChangePolicy,
}: {
  database: DatabaseDetails;
  mayChangePolicy: boolean;
}) {
  const [opened, { open, close }] = useDisclosure(false);
  return (
    <>
      <Button onClick={open}>Request access</Button>
      <Modal
        opened={opened}
        onClose={close}
        title={`Request access to ${database.name}`}
        size="lg"
      >
        <RequestAccessForm
          database={database}
          mayChangePolicy={mayChangePolicy}
          onCancel={close}
        />
      </Modal>
    </>
  );
}

function RetireButton({ database }: { database: DatabaseDetails }) {
  const [opened, { open, close }] = useDisclosure(false);
  // The version the retirement is decided from: the database as shown when the dialog opened.
  const [version, setVersion] = useState(database.version);
  const queryClient = useQueryClient();
  const retire = useMutation({
    mutationFn: () => retireDatabase(database.id, version),
    onSuccess: async () => {
      close();
      await queryClient.invalidateQueries({ queryKey: ["databases"] });
      await queryClient.invalidateQueries({
        queryKey: ["database", database.id],
      });
      notifications.show({
        color: "green",
        message: `${database.name} is retired.`,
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
      setVersion(latest.version);
      retire.reset();
    },
  });

  return (
    <>
      <Button
        color="red"
        variant="light"
        onClick={() => {
          setVersion(database.version);
          retire.reset();
          reload.reset();
          open();
        }}
      >
        Retire
      </Button>
      <Modal opened={opened} onClose={close} title={`Retire ${database.name}?`}>
        <Stack>
          <Text>
            A retired database is never deleted: it stays listed apart, accepts
            no change and no new request. Its endpoint can be registered again
            afterwards.
          </Text>
          {retire.isError && isStaleVersion(retire.error) && (
            <StaleVersionAlert
              title="Someone else changed this database"
              reloading={reload.isPending}
              onReload={() => {
                reload.mutate();
              }}
            >
              It changed since this page read it, so it was not retired. Reload
              the latest version, check it, then retire it if you still mean to.
            </StaleVersionAlert>
          )}
          {retire.isError && !isStaleVersion(retire.error) && (
            <Alert color="red">{errorMessage(retire.error)}</Alert>
          )}
          {reload.isError && (
            <Alert color="red">{errorMessage(reload.error)}</Alert>
          )}
          <Group justify="end">
            <Button variant="default" onClick={close}>
              Cancel
            </Button>
            <Button
              color="red"
              loading={retire.isPending}
              onClick={() => {
                retire.mutate();
              }}
            >
              Retire
            </Button>
          </Group>
        </Stack>
      </Modal>
    </>
  );
}
