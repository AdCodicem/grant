import { Text } from "@mantine/core";

import type { Person } from "../api/identity";

/** A person by name, their subject next to it; the subject alone when Grant knows no name. */
export function PersonName({
  subject,
  person,
}: {
  subject: string;
  person: Person | undefined;
}) {
  const name = person?.name ?? null;
  if (name === null || name === subject) {
    return <span>{subject}</span>;
  }
  return (
    <span>
      {name}{" "}
      <Text span c="dimmed" size="sm">
        {subject}
      </Text>
    </span>
  );
}
