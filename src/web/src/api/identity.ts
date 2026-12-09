import { api } from "./client";

// The people directory (docs/website/docs/reference): the people who signed in, as of
// their last sign-in or session refresh.

/** A person Grant knows; name and email are null when the provider gave none. */
export interface Person {
  subject: string;
  name: string | null;
  email: string | null;
}

/** The longest search text the host accepts. */
export const maxSearchLength = 100;
/** The most subjects one call resolves. */
export const maxSubjects = 100;

const people = "/api/identity/people";

/** The people whose name or email contains the text, or whose subject starts with it (at most 20). */
export const searchPeople = (text: string) =>
  api.get<Person[]>(
    `${people}?${new URLSearchParams({ search: text.trim().slice(0, maxSearchLength) }).toString()}`,
  );

/** The people among these subjects that Grant knows; the unknown ones are left out. */
export function findPeople(subjects: readonly string[]): Promise<Person[]> {
  const query = new URLSearchParams();
  for (const subject of subjects.slice(0, maxSubjects)) {
    query.append("subject", subject);
  }
  return api.get<Person[]>(`${people}?${query.toString()}`);
}
