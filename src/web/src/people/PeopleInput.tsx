import { Pill, Stack, TagsInput, Text } from "@mantine/core";
import { useDebouncedValue } from "@mantine/hooks";
import { useQuery } from "@tanstack/react-query";
import { useState, type ReactNode } from "react";

import { searchPeople, type Person } from "../api/identity";
import { usePeople } from "./usePeople";

/**
 * Picks people by their subjects: typing searches the people directory by name, email or
 * subject, and Enter adds what is typed as a raw subject, for someone who never signed in.
 */
export function PeopleInput({
  label,
  description,
  value,
  onChange,
  error,
}: {
  label: string;
  description: string;
  value: string[];
  onChange: (value: string[]) => void;
  error?: ReactNode;
}) {
  const [search, setSearch] = useState("");
  const [term] = useDebouncedValue(search.trim(), 250);
  const found = useQuery({
    queryKey: ["people-search", term],
    queryFn: () => searchPeople(term),
    enabled: term.length > 0,
    staleTime: 30_000,
  });
  const known = usePeople(value);
  const [picked, setPicked] = useState<ReadonlyMap<string, Person>>(new Map());
  const results = found.data ?? [];
  const personOf = (subject: string) =>
    known.get(subject) ??
    picked.get(subject) ??
    results.find((person) => person.subject === subject);

  return (
    <TagsInput
      label={label}
      description={description}
      value={value}
      onChange={onChange}
      error={error}
      searchValue={search}
      onSearchChange={setSearch}
      acceptValueOnBlur={false}
      data={results
        .filter((person) => !value.includes(person.subject))
        .map((person) => person.subject)}
      // The directory already matched the text: keep every person it answered.
      filter={({ options }) => options}
      onOptionSubmit={(subject) => {
        const person = results.find((item) => item.subject === subject);
        if (person !== undefined) {
          setPicked((current) => new Map(current).set(subject, person));
        }
      }}
      renderOption={({ option }) => (
        <PersonOption subject={option.value} person={personOf(option.value)} />
      )}
      renderPill={({ option, onRemove, disabled }) => {
        const subject = String(option.value);
        const name = personOf(subject)?.name ?? null;
        return (
          <Pill
            withRemoveButton={disabled !== true && onRemove !== undefined}
            onRemove={() => onRemove?.()}
          >
            {name === null ? subject : `${name} (${subject})`}
          </Pill>
        );
      }}
    />
  );
}

function PersonOption({
  subject,
  person,
}: {
  subject: string;
  person: Person | undefined;
}) {
  return (
    <Stack gap={0}>
      <Text size="sm">{person?.name ?? subject}</Text>
      <Text size="xs" c="dimmed">
        {[person?.email, subject].filter(Boolean).join(" · ")}
      </Text>
    </Stack>
  );
}
