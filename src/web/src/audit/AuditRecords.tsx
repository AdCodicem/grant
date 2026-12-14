import {
  Alert,
  Autocomplete,
  Button,
  Group,
  Loader,
  Select,
  Stack,
  Table,
  Text,
  TextInput,
} from "@mantine/core";
import { useDebouncedValue } from "@mantine/hooks";
import { useInfiniteQuery, useQuery } from "@tanstack/react-query";
import { useState } from "react";

import {
  auditExportUrl,
  auditKeys,
  listAuditRecords,
  type AuditFilters,
} from "../api/audit";
import { errorMessage } from "../api/client";
import { searchPeople } from "../api/identity";
import { formatInstant } from "../format";
import { options } from "../inventory/labels";
import { PersonName } from "../people/PersonName";
import { usePeople } from "../people/usePeople";
import { ActionName, OutcomeBadge, TargetName } from "./AuditLabels";
import {
  useAuditFilters,
  type AuditFilterValues,
  type FixedAuditFilters,
} from "./filters";
import { actionGroups, categoryLabels, outcomeLabels } from "./labels";
import { useDatabaseNames } from "./useDatabaseNames";

/**
 * Audit records, newest first, a page at a time: the filters the screen does not fix, the
 * records the host lets the user see that match them, and their export.
 */
export function AuditRecords({
  fixed = {},
  label,
}: {
  /** The criteria the screen fixes: they are not offered as filters. */
  fixed?: FixedAuditFilters;
  /** What the table lists, for assistive technologies. */
  label: string;
}) {
  const { values, filters, set, clear, filtered } = useAuditFilters(fixed);
  const databaseNames = useDatabaseNames();
  const records = useInfiniteQuery({
    queryKey: auditKeys.records(filters),
    queryFn: ({ pageParam }) => listAuditRecords(filters, pageParam),
    initialPageParam: null as number | null,
    getNextPageParam: (page) => page.nextCursor,
  });
  const items = records.data?.pages.flatMap((page) => page.items) ?? [];
  const people = usePeople(items.map((record) => record.actor));

  return (
    <Stack gap="md">
      <Group align="end" gap="sm" wrap="wrap">
        <FilterFields
          values={values}
          fixed={fixed}
          databaseNames={databaseNames}
          onChange={set}
        />
        {filtered && (
          <Button variant="subtle" onClick={clear}>
            Clear the filters
          </Button>
        )}
      </Group>

      <ExportLinks filters={filters} />

      {records.isPending && <Loader aria-label="Loading the records" />}
      {/* A failed next page keeps the records shown: its own alert says so below. */}
      {records.isError && !records.isFetchNextPageError && (
        <Alert color="red" title="The records could not be listed">
          {errorMessage(records.error)}
        </Alert>
      )}
      {records.isSuccess && items.length === 0 && (
        <Text c="dimmed">
          {filtered ? "No record matches." : "No record yet."}
        </Text>
      )}
      {items.length > 0 && (
        <Table.ScrollContainer minWidth={760}>
          <Table striped highlightOnHover aria-label={label}>
            <Table.Thead>
              <Table.Tr>
                <Table.Th>When</Table.Th>
                <Table.Th>Action</Table.Th>
                <Table.Th>Actor</Table.Th>
                <Table.Th>Concerns</Table.Th>
                <Table.Th>Category</Table.Th>
                <Table.Th>Outcome</Table.Th>
              </Table.Tr>
            </Table.Thead>
            <Table.Tbody>
              {items.map((record) => (
                <Table.Tr key={record.sequence}>
                  <Table.Td>
                    <Text size="sm">{formatInstant(record.occurredAt)}</Text>
                    <Text size="xs" c="dimmed">
                      #{record.sequence}
                    </Text>
                  </Table.Td>
                  <Table.Td>
                    <ActionName
                      action={record.action}
                      to={`/audit/${String(record.sequence)}`}
                    />
                  </Table.Td>
                  <Table.Td>
                    <PersonName
                      subject={record.actor}
                      person={people.get(record.actor)}
                    />
                  </Table.Td>
                  <Table.Td>
                    <Stack gap={2}>
                      {record.targets.map((target) => (
                        <Text size="sm" key={`${target.type}:${target.id}`}>
                          <TargetName
                            target={target}
                            databaseNames={databaseNames}
                          />
                        </Text>
                      ))}
                    </Stack>
                  </Table.Td>
                  <Table.Td>{categoryLabels[record.category]}</Table.Td>
                  <Table.Td>
                    <OutcomeBadge outcome={record.outcome} />
                  </Table.Td>
                </Table.Tr>
              ))}
            </Table.Tbody>
          </Table>
        </Table.ScrollContainer>
      )}
      {items.length > 0 && (
        <Group gap="sm">
          {records.hasNextPage && (
            <Button
              variant="default"
              loading={records.isFetchingNextPage}
              onClick={() => {
                void records.fetchNextPage();
              }}
            >
              Load more
            </Button>
          )}
          <Text size="sm" c="dimmed" role="status">
            {items.length === 1
              ? "1 record shown"
              : `${String(items.length)} records shown`}
            {records.hasNextPage ? ", older ones follow" : ""}
          </Text>
        </Group>
      )}
      {records.isFetchNextPageError && (
        <Alert color="red" title="The next records could not be listed">
          {errorMessage(records.error)}
        </Alert>
      )}
    </Stack>
  );
}

function FilterFields({
  values,
  fixed,
  databaseNames,
  onChange,
}: {
  values: AuditFilterValues;
  fixed: FixedAuditFilters;
  databaseNames: ReadonlyMap<string, string>;
  onChange: (name: keyof AuditFilterValues, value: string | null) => void;
}) {
  const databaseOptions = [...databaseNames]
    .map(([value, label]) => ({ value, label }))
    .sort((a, b) => a.label.localeCompare(b.label));
  if (
    values.database !== null &&
    !databaseNames.has(values.database) &&
    fixed.database === undefined
  ) {
    databaseOptions.push({ value: values.database, label: values.database });
  }
  const actionOptions = actionGroups.map(({ group, actions }) => ({
    group,
    items: Object.entries(actions).map(([value, label]) => ({
      value,
      label: `${label} (${value})`,
    })),
  }));
  if (
    values.action !== null &&
    !actionOptions.some(({ items }) =>
      items.some((item) => item.value === values.action),
    )
  ) {
    actionOptions.push({
      group: "Other",
      items: [{ value: values.action, label: values.action }],
    });
  }

  return (
    <>
      <TextInput
        type="date"
        label="From"
        value={values.from ?? ""}
        max={values.to ?? undefined}
        onChange={(event) => {
          onChange("from", event.currentTarget.value);
        }}
      />
      <TextInput
        type="date"
        label="To"
        value={values.to ?? ""}
        min={values.from ?? undefined}
        onChange={(event) => {
          onChange("to", event.currentTarget.value);
        }}
      />
      {fixed.actor === undefined && (
        <ActorFilter
          // A new value from the query string starts the field over.
          key={values.actor ?? ""}
          value={values.actor}
          onChange={(value) => {
            onChange("actor", value);
          }}
        />
      )}
      {fixed.database === undefined && (
        <Select
          label="Database"
          placeholder="All"
          clearable
          searchable
          data={databaseOptions}
          value={values.database}
          onChange={(value) => {
            onChange("database", value);
          }}
        />
      )}
      <Select
        label="Action"
        placeholder="All"
        clearable
        searchable
        maxDropdownHeight={320}
        comboboxProps={{ width: 380, position: "bottom-start" }}
        data={actionOptions}
        value={values.action}
        onChange={(value) => {
          onChange("action", value);
        }}
      />
      <Select
        label="Category"
        placeholder="All"
        clearable
        data={options(categoryLabels)}
        value={values.category}
        onChange={(value) => {
          onChange("category", value);
        }}
        w={160}
      />
      <Select
        label="Outcome"
        placeholder="All"
        clearable
        data={Object.entries(outcomeLabels).map(([value, { label }]) => ({
          value,
          label,
        }))}
        value={values.outcome}
        onChange={(value) => {
          onChange("outcome", value);
        }}
        w={140}
      />
    </>
  );
}

/**
 * Who did the actions, by subject: typing searches the people directory; Enter, a choice
 * or leaving the field applies what it holds, so a subject the directory does not know
 * (`grant`, `anonymous`) works too.
 */
function ActorFilter({
  value,
  onChange,
}: {
  value: string | null;
  onChange: (value: string | null) => void;
}) {
  const [text, setText] = useState(value ?? "");
  const [term] = useDebouncedValue(text.trim(), 250);
  const found = useQuery({
    queryKey: ["people-search", term],
    queryFn: () => searchPeople(term),
    enabled: term.length > 0 && term !== value,
    staleTime: 30_000,
  });
  const results = found.data ?? [];
  const apply = (subject: string) => {
    const trimmed = subject.trim();
    if (trimmed !== (value ?? "")) {
      onChange(trimmed === "" ? null : trimmed);
    }
  };

  return (
    <Autocomplete
      label="Actor"
      placeholder="Anyone"
      value={text}
      onChange={setText}
      data={results.map((person) => person.subject)}
      // The directory already matched the text: keep every person it answered.
      filter={({ options: items }) => items}
      onOptionSubmit={(subject) => {
        setText(subject);
        apply(subject);
      }}
      onKeyDown={(event) => {
        if (event.key === "Enter") {
          apply(event.currentTarget.value);
        }
      }}
      onBlur={(event) => {
        apply(event.currentTarget.value);
      }}
      renderOption={({ option }) => {
        const person = results.find((item) => item.subject === option.value);
        return (
          <Stack gap={0}>
            <Text size="sm">{person?.name ?? option.value}</Text>
            <Text size="xs" c="dimmed">
              {[person?.email, option.value].filter(Boolean).join(" · ")}
            </Text>
          </Stack>
        );
      }}
    />
  );
}

/** The records that match the filters, as a file: every page, oldest first. */
function ExportLinks({ filters }: { filters: AuditFilters }) {
  return (
    <Group gap="xs">
      <Button
        component="a"
        href={auditExportUrl(filters, "jsonl")}
        download
        variant="default"
        size="xs"
      >
        Export as JSON Lines
      </Button>
      <Button
        component="a"
        href={auditExportUrl(filters, "csv")}
        download
        variant="default"
        size="xs"
      >
        Export as CSV
      </Button>
    </Group>
  );
}
