import {
  Alert,
  Anchor,
  Button,
  Checkbox,
  Group,
  Loader,
  NumberInput,
  Select,
  Stack,
  TagsInput,
  TextInput,
  Title,
} from "@mantine/core";
import { useForm } from "@mantine/form";
import { notifications } from "@mantine/notifications";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { Link, Navigate, useNavigate, useParams } from "react-router";

import { ApiError, errorMessage, isStaleVersion } from "../api/client";
import {
  editDatabase,
  getDatabase,
  listEnvironments,
  registerDatabase,
  type AccessProfile,
  type DatabaseDetails,
  type DatabaseEngine,
  type DatabaseHosting,
} from "../api/inventory";
import { StaleVersionAlert } from "../components/StaleVersionAlert";
import {
  defaultPorts,
  engineLabels,
  hostingLabels,
  options,
  profileDescriptions,
  profileLabels,
  profileOrder,
} from "../inventory/labels";
import { PeopleInput } from "../people/PeopleInput";
import { useSession } from "../session/useSession";

interface FormValues {
  name: string;
  engine: DatabaseEngine;
  environment: string;
  hosting: DatabaseHosting;
  host: string;
  port: number | string;
  catalog: string;
  connectionSecret: string;
  ownerUsers: string[];
  ownerGroups: string[];
  profiles: AccessProfile[];
}

const fields = [
  "name",
  "engine",
  "environment",
  "hosting",
  "host",
  "port",
  "catalog",
  "connectionSecret",
  "profiles",
] as const;

function valuesOf(existing: DatabaseDetails | undefined): FormValues {
  return {
    name: existing?.name ?? "",
    engine: existing?.engine ?? "postgresql",
    environment: existing?.environment ?? "",
    hosting: existing?.hosting ?? "self-managed",
    host: existing?.host ?? "",
    port: existing?.port ?? defaultPorts.postgresql,
    catalog: existing?.catalog ?? "",
    connectionSecret: existing?.connectionSecret ?? "",
    ownerUsers: [],
    ownerGroups: [],
    profiles: ["read"],
  };
}

/** Registers a database, or edits one when the route names it. */
export function DatabaseFormPage() {
  const { id } = useParams();
  const { isInventoryAdministrator } = useSession();

  if (!isInventoryAdministrator) {
    return <Navigate to="/databases" replace />;
  }
  return id === undefined ? (
    <DatabaseForm existing={undefined} />
  ) : (
    <EditDatabaseForm id={id} />
  );
}

function EditDatabaseForm({ id }: { id: string }) {
  const database = useQuery({
    queryKey: ["database", id],
    queryFn: () => getDatabase(id),
  });

  if (database.isPending) {
    return <Loader aria-label="Loading the database" />;
  }
  if (database.isError) {
    return (
      <Alert color="red" title="The database could not be read">
        {errorMessage(database.error)}
      </Alert>
    );
  }
  return <DatabaseForm existing={database.data} />;
}

function DatabaseForm({ existing }: { existing: DatabaseDetails | undefined }) {
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const environments = useQuery({
    queryKey: ["environments"],
    queryFn: listEnvironments,
  });
  // The version the edit is made from: the one read when the form opened, or the latest once the
  // user reloads it; a refetch never replaces it behind their back.
  const [base, setBase] = useState(existing);
  const editing = base !== undefined;

  const form = useForm<FormValues>({
    initialValues: valuesOf(existing),
    validate: {
      name: (value) => (value.trim() === "" ? "Name the database." : null),
      environment: (value) => (value === "" ? "Choose an environment." : null),
      host: (value) =>
        value.trim() === ""
          ? "Give the server's DNS name or IP address."
          : null,
      port: (value) =>
        typeof value === "number" && value >= 1 && value <= 65535
          ? null
          : "A port is between 1 and 65535.",
      catalog: (value) =>
        value.trim() === "" ? "Give the database's name on its server." : null,
      profiles: (value) =>
        value.length === 0 ? "Offer at least one profile." : null,
    },
  });

  const save = useMutation({
    mutationFn: async (values: FormValues) => {
      const attributes = {
        name: values.name,
        environment: values.environment,
        hosting: values.hosting,
        host: values.host,
        port: Number(values.port),
        catalog: values.catalog,
        connectionSecret:
          values.connectionSecret.trim() === ""
            ? null
            : values.connectionSecret.trim(),
      };
      if (base !== undefined) {
        await editDatabase(base.id, base.version, attributes);
        return base.id;
      }
      const created = await registerDatabase({
        ...attributes,
        engine: values.engine,
        owners: { users: values.ownerUsers, groups: values.ownerGroups },
        profiles: profileOrder.filter((profile) =>
          values.profiles.includes(profile),
        ),
      });
      return created.id;
    },
    onSuccess: async (id) => {
      await queryClient.invalidateQueries({ queryKey: ["databases"] });
      await queryClient.invalidateQueries({ queryKey: ["database", id] });
      notifications.show({
        color: "green",
        message: editing
          ? "The database was saved."
          : "The database was registered.",
      });
      await navigate(`/databases/${id}`);
    },
    onError: (error) => {
      if (error instanceof ApiError) {
        for (const field of fields) {
          const messages = error.fieldErrors(field);
          if (messages.length > 0) {
            form.setFieldError(field, messages.join(" "));
          }
        }
      }
    },
  });
  const reload = useMutation({
    mutationFn: (id: string) =>
      queryClient.query({
        queryKey: ["database", id],
        queryFn: () => getDatabase(id),
        staleTime: 0,
      }),
    onSuccess: (latest) => {
      setBase(latest);
      form.setInitialValues(valuesOf(latest));
      form.setValues(valuesOf(latest));
      save.reset();
    },
  });

  return (
    <Stack gap="md" maw={640}>
      <Title order={1}>
        {editing ? `Edit ${base.name}` : "Register a database"}
      </Title>
      {editing && save.isError && isStaleVersion(save.error) && (
        <StaleVersionAlert
          title="Someone else changed this database"
          reloading={reload.isPending}
          onReload={() => {
            reload.mutate(base.id);
          }}
        >
          It changed since you opened this form, so nothing was saved. Your
          changes are still below: reload the latest version, then make them
          again.
        </StaleVersionAlert>
      )}
      {reload.isError && (
        <Alert color="red" title="The latest version could not be read">
          {errorMessage(reload.error)}
        </Alert>
      )}
      {save.isError && !isStaleVersion(save.error) && (
        <Alert
          color="red"
          title={
            editing
              ? "The database was not saved"
              : "The database was not registered"
          }
        >
          {errorMessage(save.error)}
        </Alert>
      )}
      <form
        onSubmit={form.onSubmit((values) => {
          save.mutate(values);
        })}
        noValidate
      >
        <Stack gap="sm">
          <TextInput label="Name" required {...form.getInputProps("name")} />
          <Select
            label="Engine"
            required
            disabled={editing}
            description={
              editing
                ? "The engine never changes: retire the database and register another."
                : undefined
            }
            data={options(engineLabels)}
            allowDeselect={false}
            {...form.getInputProps("engine")}
            onChange={(value) => {
              // allowDeselect is off: the value is always one of the engines.
              const engine = value as DatabaseEngine;
              form.setFieldValue("engine", engine);
              form.setFieldValue("port", defaultPorts[engine]);
            }}
          />
          <Select
            label="Environment"
            required
            data={(environments.data ?? []).map(
              (environment) => environment.name,
            )}
            description={
              <>
                Missing one?{" "}
                <Anchor component={Link} to="/environments" size="xs">
                  Define it
                </Anchor>{" "}
                first.
              </>
            }
            {...form.getInputProps("environment")}
          />
          <Select
            label="Hosting"
            required
            data={options(hostingLabels)}
            allowDeselect={false}
            {...form.getInputProps("hosting")}
          />
          <Group grow align="start">
            <TextInput label="Host" required {...form.getInputProps("host")} />
            <NumberInput
              label="Port"
              required
              min={1}
              max={65535}
              allowDecimal={false}
              {...form.getInputProps("port")}
            />
          </Group>
          <TextInput
            label="Catalog"
            description="The database's name on its server."
            required
            {...form.getInputProps("catalog")}
          />
          <TextInput
            label="Connection secret"
            description="The name of the secret that holds Grant's credential for the server, never the credential itself."
            placeholder="sales-production"
            {...form.getInputProps("connectionSecret")}
          />
          {!editing && (
            <>
              <PeopleInput
                label="Owner users"
                description="Search by name or email, or type an OpenID Connect subject (sub) and press Enter. Owners approve requests; a database without an owner cannot be requested."
                value={form.values.ownerUsers}
                onChange={(users) => {
                  form.setFieldValue("ownerUsers", users);
                }}
                error={form.errors.ownerUsers}
              />
              <TagsInput
                label="Owner groups"
                description="As the identity provider's groups claim names them."
                {...form.getInputProps("ownerGroups")}
              />
              <Checkbox.Group
                label="Access profiles"
                description="What people may request on this database."
                required
                {...form.getInputProps("profiles")}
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
            </>
          )}
          <Group>
            <Button type="submit" loading={save.isPending}>
              {editing ? "Save" : "Register"}
            </Button>
            <Button
              variant="default"
              component={Link}
              to={editing ? `/databases/${base.id}` : "/databases"}
            >
              Cancel
            </Button>
          </Group>
        </Stack>
      </form>
    </Stack>
  );
}
