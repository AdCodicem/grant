import {
  Alert,
  Anchor,
  Card,
  Code,
  Group,
  Loader,
  SimpleGrid,
  Stack,
  Table,
  Text,
  Title,
} from "@mantine/core";
import { useQuery } from "@tanstack/react-query";
import type { ReactNode } from "react";
import { Link, useParams } from "react-router";

import { auditKeys, getAuditRecord, type AuditRecord } from "../api/audit";
import { ApiError, errorMessage } from "../api/client";
import { ActionName, OutcomeBadge, TargetName } from "../audit/AuditLabels";
import { changedFields } from "../audit/changes";
import { categoryLabels } from "../audit/labels";
import { useDatabaseNames } from "../audit/useDatabaseNames";
import { Field } from "../components/Field";
import { formatInstant } from "../format";
import { PersonName } from "../people/PersonName";
import { usePeople } from "../people/usePeople";

/** One audit record, every field of it: what changed, its targets, its source and its hashes. */
export function AuditRecordPage() {
  const { sequence = "" } = useParams();
  const number = /^[1-9]\d*$/.test(sequence) ? Number(sequence) : null;
  const record = useQuery({
    queryKey: auditKeys.record(number ?? 0),
    queryFn: () => getAuditRecord(number ?? 0),
    enabled: number !== null,
  });

  if (number === null || (record.isError && isNotFound(record.error))) {
    return (
      <Alert color="yellow" title="No such record">
        It does not exist, or it is not one you may see.
      </Alert>
    );
  }
  if (record.isPending) {
    return <Loader aria-label="Loading the record" />;
  }
  if (record.isError) {
    return (
      <Alert color="red" title="The record could not be read">
        {errorMessage(record.error)}
      </Alert>
    );
  }
  return <RecordView record={record.data} />;
}

function isNotFound(error: unknown): boolean {
  return error instanceof ApiError && error.status === 404;
}

function RecordView({ record }: { record: AuditRecord }) {
  const people = usePeople([record.actor]);
  const databaseNames = useDatabaseNames();
  const changes = changedFields(record.details);

  return (
    <Stack gap="md" maw={960}>
      <Anchor component={Link} to="/audit" size="sm">
        Audit trail
      </Anchor>
      <Group gap="xs" align="center">
        <Title order={1}>Record #{record.sequence}</Title>
        <OutcomeBadge outcome={record.outcome} />
      </Group>

      <Card withBorder>
        <SimpleGrid cols={{ base: 1, sm: 2 }} spacing="sm">
          <Field label="Action">
            <ActionName action={record.action} />
          </Field>
          <Field label="Category">{categoryLabels[record.category]}</Field>
          <Field label="Actor">
            <PersonName
              subject={record.actor}
              person={people.get(record.actor)}
            />
          </Field>
          <Field label="Reason">
            {record.reason ?? <Text c="dimmed">None</Text>}
          </Field>
          <Field label="Occurred">{formatInstant(record.occurredAt)}</Field>
          <Field label="Recorded">{formatInstant(record.recordedAt)}</Field>
          <Field label="Event">
            <Mono>{record.eventId}</Mono>
          </Field>
        </SimpleGrid>
      </Card>

      <Section title="Concerns">
        {record.targets.length === 0 ? (
          <Text c="dimmed">Nothing in particular.</Text>
        ) : (
          <Table>
            <Table.Thead>
              <Table.Tr>
                <Table.Th>Target</Table.Th>
                <Table.Th>Type</Table.Th>
                <Table.Th>Identifier</Table.Th>
              </Table.Tr>
            </Table.Thead>
            <Table.Tbody>
              {record.targets.map((target) => (
                <Table.Tr key={`${target.type}:${target.id}`}>
                  <Table.Td>
                    <TargetName target={target} databaseNames={databaseNames} />
                  </Table.Td>
                  <Table.Td>
                    <Code>{target.type}</Code>
                  </Table.Td>
                  <Table.Td>
                    <Mono>{target.id}</Mono>
                  </Table.Td>
                </Table.Tr>
              ))}
            </Table.Tbody>
          </Table>
        )}
      </Section>

      {changes.length > 0 && (
        <Section title="Changes">
          <Table.ScrollContainer minWidth={480}>
            <Table>
              <Table.Thead>
                <Table.Tr>
                  <Table.Th>Field</Table.Th>
                  <Table.Th>Before</Table.Th>
                  <Table.Th>After</Table.Th>
                </Table.Tr>
              </Table.Thead>
              <Table.Tbody>
                {changes.map((change) => (
                  <Table.Tr key={change.field}>
                    <Table.Td>
                      <Code>{change.field}</Code>
                    </Table.Td>
                    <Table.Td>{show(change.previous)}</Table.Td>
                    <Table.Td>{show(change.current)}</Table.Td>
                  </Table.Tr>
                ))}
              </Table.Tbody>
            </Table>
          </Table.ScrollContainer>
        </Section>
      )}

      <Section title="Details">
        {record.details === null ? (
          <Text c="dimmed">None.</Text>
        ) : (
          <Code block aria-label="Details as JSON">
            {JSON.stringify(record.details, null, 2)}
          </Code>
        )}
      </Section>

      <Section title="Source">
        <SimpleGrid cols={{ base: 1, sm: 2 }} spacing="sm">
          <Field label="Client address">
            {record.clientAddress ?? <Text c="dimmed">None</Text>}
          </Field>
          <Field label="Trace">
            {record.traceId === null ? (
              <Text c="dimmed">None</Text>
            ) : (
              <Mono>{record.traceId}</Mono>
            )}
          </Field>
          <Field label="User agent">
            {record.userAgent ?? <Text c="dimmed">None</Text>}
          </Field>
        </SimpleGrid>
      </Section>

      <Section title="Chain">
        <Stack gap="sm">
          <Field label="Previous hash">
            <Mono>{record.previousHash}</Mono>
          </Field>
          <Field label="Hash">
            <Mono>{record.hash}</Mono>
          </Field>
        </Stack>
      </Section>
    </Stack>
  );
}

function Section({ title, children }: { title: string; children: ReactNode }) {
  return (
    <Card withBorder>
      <Stack gap="sm">
        <Title order={2} size="h4">
          {title}
        </Title>
        {children}
      </Stack>
    </Card>
  );
}

/** An identifier or a hash: monospace, and broken anywhere on a narrow screen. */
function Mono({ children }: { children: ReactNode }) {
  return <Code style={{ wordBreak: "break-all" }}>{children}</Code>;
}

function show(value: unknown): ReactNode {
  if (value === null || value === undefined) {
    return <Text c="dimmed">None</Text>;
  }
  return (
    <Mono>{typeof value === "string" ? value : JSON.stringify(value)}</Mono>
  );
}
