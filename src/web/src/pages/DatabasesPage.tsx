import {
  Alert,
  Anchor,
  Badge,
  Button,
  Group,
  Loader,
  SegmentedControl,
  Select,
  Stack,
  Table,
  Text,
  TextInput,
  Title,
} from "@mantine/core";
import { useQuery } from "@tanstack/react-query";
import { useState } from "react";
import { Link } from "react-router";

import { errorMessage } from "../api/client";
import {
  listDatabases,
  listEnvironments,
  type DatabaseStatus,
  type EnvironmentKind,
} from "../api/inventory";
import {
  engineLabels,
  hostingLabels,
  kindLabels,
  options,
} from "../inventory/labels";
import { KindBadge } from "../inventory/KindBadge";
import { useSession } from "../session/useSession";

/** The inventory: administrators see every database, other users those they could request. */
export function DatabasesPage() {
  const { isInventoryAdministrator } = useSession();
  const [status, setStatus] = useState<DatabaseStatus>("active");
  const [environment, setEnvironment] = useState<string | null>(null);
  const [kind, setKind] = useState<EnvironmentKind | null>(null);
  const [search, setSearch] = useState("");

  const environments = useQuery({
    queryKey: ["environments"],
    queryFn: listEnvironments,
  });
  const databases = useQuery({
    queryKey: ["databases", { status, environment, kind }],
    queryFn: () => listDatabases({ status, environment, kind }),
  });

  const term = search.trim().toLowerCase();
  const shown = (databases.data ?? []).filter((database) =>
    database.name.toLowerCase().includes(term),
  );

  return (
    <Stack gap="md">
      <Group justify="space-between">
        <Title order={1}>Databases</Title>
        {isInventoryAdministrator && (
          <Button component={Link} to="/databases/new">
            Register a database
          </Button>
        )}
      </Group>

      <Group align="end" gap="sm" wrap="wrap">
        {isInventoryAdministrator && (
          <SegmentedControl
            aria-label="Status"
            value={status}
            onChange={(value) => {
              setStatus(value);
            }}
            data={[
              { value: "active", label: "Governed" },
              { value: "retired", label: "Retired" },
            ]}
          />
        )}
        <TextInput
          label="Name"
          placeholder="Search by name"
          value={search}
          onChange={(event) => {
            setSearch(event.currentTarget.value);
          }}
        />
        <Select
          label="Environment"
          placeholder="All"
          clearable
          data={(environments.data ?? []).map((item) => item.name)}
          value={environment}
          onChange={setEnvironment}
        />
        <Select
          label="Kind"
          placeholder="All"
          clearable
          data={options(kindLabels)}
          value={kind}
          onChange={(value) => {
            setKind(value);
          }}
        />
      </Group>

      {databases.isPending && <Loader aria-label="Loading databases" />}
      {databases.isError && (
        <Alert color="red" title="The databases could not be listed">
          {errorMessage(databases.error)}
        </Alert>
      )}
      {databases.isSuccess && shown.length === 0 && (
        <Text c="dimmed">
          {isInventoryAdministrator
            ? "No database matches."
            : "No database you could request matches."}
        </Text>
      )}
      {shown.length > 0 && (
        <Table striped highlightOnHover>
          <Table.Thead>
            <Table.Tr>
              <Table.Th>Name</Table.Th>
              <Table.Th>Engine</Table.Th>
              <Table.Th>Environment</Table.Th>
              <Table.Th>Hosting</Table.Th>
              <Table.Th>Owners</Table.Th>
            </Table.Tr>
          </Table.Thead>
          <Table.Tbody>
            {shown.map((database) => (
              <Table.Tr key={database.id}>
                <Table.Td>
                  <Anchor component={Link} to={`/databases/${database.id}`}>
                    {database.name}
                  </Anchor>
                  {database.retiredAt !== null && (
                    <Badge ml="xs" color="gray" variant="light">
                      Retired
                    </Badge>
                  )}
                </Table.Td>
                <Table.Td>{engineLabels[database.engine]}</Table.Td>
                <Table.Td>
                  <Group gap="xs">
                    <span>{database.environment}</span>
                    <KindBadge kind={database.environmentKind} />
                  </Group>
                </Table.Td>
                <Table.Td>{hostingLabels[database.hosting]}</Table.Td>
                <Table.Td>
                  {database.owners.users.length +
                    database.owners.groups.length ===
                  0 ? (
                    <Text c="orange" size="sm">
                      None
                    </Text>
                  ) : (
                    [...database.owners.users, ...database.owners.groups].join(
                      ", ",
                    )
                  )}
                </Table.Td>
              </Table.Tr>
            ))}
          </Table.Tbody>
        </Table>
      )}
    </Stack>
  );
}
