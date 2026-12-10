export interface Change {
  field: string;
  previous: unknown;
  current: unknown;
}

/**
 * The fields an action changed, from its details: a field written `{ previous, current }`,
 * and a pair `previousName` and `name` (the reference lists both forms).
 */
export function changedFields(
  details: Record<string, unknown> | null,
): Change[] {
  if (details === null) {
    return [];
  }
  const changes: Change[] = [];
  for (const [field, value] of Object.entries(details)) {
    if (
      typeof value === "object" &&
      value !== null &&
      !Array.isArray(value) &&
      Object.keys(value).sort().join() === "current,previous"
    ) {
      const pair = value as { previous: unknown; current: unknown };
      changes.push({ field, previous: pair.previous, current: pair.current });
      continue;
    }
    const match = /^previous([A-Z])(.*)$/.exec(field);
    if (match !== null) {
      const [, first = "", rest = ""] = match;
      const name = first.toLowerCase() + rest;
      if (Object.hasOwn(details, name)) {
        changes.push({ field: name, previous: value, current: details[name] });
      }
    }
  }
  return changes;
}
