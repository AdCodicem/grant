import { useQuery } from "@tanstack/react-query";
import { useMemo } from "react";

import { findPeople, type Person } from "../api/identity";

/**
 * The people Grant knows among these subjects, by subject. A subject the directory does
 * not know, or a directory that does not answer, leaves the subject to be shown as is.
 */
export function usePeople(
  subjects: readonly (string | null)[],
): ReadonlyMap<string, Person> {
  const unique = [
    ...new Set(subjects.filter((subject) => subject !== null)),
  ].sort();
  const query = useQuery({
    queryKey: ["people", unique],
    queryFn: () => findPeople(unique),
    enabled: unique.length > 0,
    staleTime: 5 * 60_000,
  });
  return useMemo(
    () => new Map((query.data ?? []).map((person) => [person.subject, person])),
    [query.data],
  );
}
