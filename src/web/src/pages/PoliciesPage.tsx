import {
  Alert,
  Badge,
  Button,
  Card,
  Group,
  Loader,
  Stack,
  Text,
  Title,
} from "@mantine/core";
import { notifications } from "@mantine/notifications";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useState, type ReactNode } from "react";
import { Navigate } from "react-router";

import { PolicyForm } from "../access/PolicyForm";
import { PolicySummary } from "../access/PolicySummary";
import {
  accessKeys,
  changeKindPolicy,
  listKindPolicies,
  type KindPolicy,
  type Policy,
} from "../api/access";
import { errorMessage } from "../api/client";
import { formatInstant } from "../format";
import { KindBadge } from "../inventory/KindBadge";
import { kindLabels } from "../inventory/labels";
import { PersonName } from "../people/PersonName";
import { usePeople } from "../people/usePeople";
import { useSession } from "../session/useSession";

/** The environment kinds' policies, which inventory administrators change. */
export function PoliciesPage() {
  const { isInventoryAdministrator } = useSession();
  if (!isInventoryAdministrator) {
    return <Navigate to="/databases" replace />;
  }
  return <KindPolicies />;
}

function KindPolicies() {
  const policies = useQuery({
    queryKey: accessKeys.kindPolicies,
    queryFn: listKindPolicies,
  });
  const people = usePeople(
    (policies.data ?? []).map((policy) => policy.modifiedBy),
  );

  return (
    <Stack gap="md" maw={960}>
      <Title order={1}>Approval policies</Title>
      <Text c="dimmed">
        Each environment kind has a policy, which decides the requests for its
        databases unless a database has its own. A change applies to the
        requests submitted afterwards; the owners and the people with an open
        request hear of it.
      </Text>
      {policies.isPending && <Loader aria-label="Loading the policies" />}
      {policies.isError && (
        <Alert color="red" title="The policies could not be read">
          {errorMessage(policies.error)}
        </Alert>
      )}
      {policies.isSuccess &&
        policies.data.map((policy) => (
          <KindPolicyCard
            key={policy.kind}
            policy={policy}
            modifiedBy={
              policy.modifiedBy === null ? null : (
                <PersonName
                  subject={policy.modifiedBy}
                  person={people.get(policy.modifiedBy)}
                />
              )
            }
          />
        ))}
    </Stack>
  );
}

function KindPolicyCard({
  policy,
  modifiedBy,
}: {
  policy: KindPolicy;
  modifiedBy: ReactNode;
}) {
  const queryClient = useQueryClient();
  const [editing, setEditing] = useState(false);
  const save = useMutation({
    mutationFn: (next: Policy) =>
      changeKindPolicy(policy.kind, next, policy.version),
    onSuccess: async () => {
      setEditing(false);
      await queryClient.invalidateQueries({ queryKey: accessKeys.all });
      notifications.show({
        color: "green",
        message: `The ${kindLabels[policy.kind].toLowerCase()} policy was saved.`,
      });
    },
  });
  const reload = useMutation({
    mutationFn: () =>
      queryClient.query({
        queryKey: accessKeys.kindPolicies,
        queryFn: listKindPolicies,
        staleTime: 0,
      }),
    onSuccess: () => {
      save.reset();
    },
  });
  const title = `${kindLabels[policy.kind]} policy`;

  return (
    <Card withBorder>
      <Stack gap="sm">
        <Group justify="space-between">
          <Group gap="xs">
            <Title order={2} size="h4">
              {title}
            </Title>
            <KindBadge kind={policy.kind} />
            {policy.isDefault && (
              <Badge variant="outline" color="gray">
                Grant's default
              </Badge>
            )}
          </Group>
          {!editing && (
            <Button
              size="xs"
              variant="default"
              aria-label={`Change the ${kindLabels[policy.kind].toLowerCase()} policy`}
              onClick={() => {
                save.reset();
                setEditing(true);
              }}
            >
              Change
            </Button>
          )}
        </Group>
        {!policy.isDefault && policy.modifiedAt !== null && (
          <Text size="sm" c="dimmed">
            Changed {formatInstant(policy.modifiedAt)}
            {modifiedBy !== null && <> by {modifiedBy}</>}
          </Text>
        )}
        {!editing && <PolicySummary policy={policy} />}
        {editing && (
          <PolicyForm
            key={policy.version ?? "default"}
            policy={policy}
            what={`the ${kindLabels[policy.kind].toLowerCase()} policy`}
            saving={save.isPending}
            error={save.error}
            onSave={(next) => {
              save.mutate(next);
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
      </Stack>
    </Card>
  );
}
