import {
  Alert,
  Button,
  Group,
  Loader,
  Select,
  Stack,
  Table,
  Text,
  TextInput,
  Title,
} from "@mantine/core";
import { useForm } from "@mantine/form";
import { notifications } from "@mantine/notifications";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";

import { ApiError, errorMessage } from "../api/client";
import {
  defineEnvironment,
  listEnvironments,
  type EnvironmentKind,
} from "../api/inventory";
import { KindBadge } from "../inventory/KindBadge";
import { kindLabels, options } from "../inventory/labels";
import { useSession } from "../session/useSession";

/** The environments and their kind; administrators define them or change their kind. */
export function EnvironmentsPage() {
  const { isInventoryAdministrator } = useSession();
  const environments = useQuery({
    queryKey: ["environments"],
    queryFn: listEnvironments,
  });

  return (
    <Stack gap="md" maw={720}>
      <Title order={1}>Environments</Title>
      <Text c="dimmed">
        An environment's slug is free; its kind decides which rules apply.
        Changing the kind reclassifies every database in it.
      </Text>
      {isInventoryAdministrator && <DefineEnvironmentForm />}
      {environments.isPending && <Loader aria-label="Loading environments" />}
      {environments.isError && (
        <Alert color="red">{errorMessage(environments.error)}</Alert>
      )}
      {environments.isSuccess && environments.data.length === 0 && (
        <Text c="dimmed">No environment yet.</Text>
      )}
      {environments.isSuccess && environments.data.length > 0 && (
        <Table>
          <Table.Thead>
            <Table.Tr>
              <Table.Th>Slug</Table.Th>
              <Table.Th>Kind</Table.Th>
            </Table.Tr>
          </Table.Thead>
          <Table.Tbody>
            {environments.data.map((environment) => (
              <Table.Tr key={environment.name}>
                <Table.Td>{environment.name}</Table.Td>
                <Table.Td>
                  <KindBadge kind={environment.kind} />
                </Table.Td>
              </Table.Tr>
            ))}
          </Table.Tbody>
        </Table>
      )}
    </Stack>
  );
}

function DefineEnvironmentForm() {
  const queryClient = useQueryClient();
  const form = useForm<{ name: string; kind: EnvironmentKind }>({
    initialValues: { name: "", kind: "non-production" },
    validate: {
      name: (value) =>
        value.trim() === "" ? "Give the environment's slug." : null,
    },
  });
  const define = useMutation({
    mutationFn: (values: { name: string; kind: EnvironmentKind }) =>
      defineEnvironment(values.name.trim(), values.kind),
    onSuccess: async (environment) => {
      form.reset();
      await queryClient.invalidateQueries({ queryKey: ["environments"] });
      await queryClient.invalidateQueries({ queryKey: ["databases"] });
      notifications.show({
        color: "green",
        message: `${environment.name} is ${kindLabels[environment.kind].toLowerCase()}.`,
      });
    },
    onError: (error) => {
      if (error instanceof ApiError && error.status === 400) {
        form.setFieldError(
          "name",
          "A slug is lowercase letters and digits, separated by single hyphens.",
        );
      }
    },
  });

  return (
    <form
      onSubmit={form.onSubmit((values) => {
        define.mutate(values);
      })}
      noValidate
    >
      <Group align="end">
        <TextInput
          label="Slug"
          placeholder="staging-eu"
          required
          {...form.getInputProps("name")}
        />
        <Select
          label="Kind"
          data={options(kindLabels)}
          allowDeselect={false}
          {...form.getInputProps("kind")}
        />
        <Button type="submit" loading={define.isPending}>
          Define or reclassify
        </Button>
      </Group>
      {define.isError &&
        !(define.error instanceof ApiError && define.error.status === 400) && (
          <Alert color="red" mt="sm">
            {errorMessage(define.error)}
          </Alert>
        )}
    </form>
  );
}
