import { useSearchParams } from "react-router";

import type { AuditCategory, AuditFilters, AuditOutcome } from "../api/audit";
import { categoryLabels, outcomeLabels } from "./labels";

// The filters of a list of records live in the page's query string, so a filtered view
// can be bookmarked, shared and gone back to. The period is a pair of days in the
// browser's time zone, both included; the host receives the instants that bound it.

/** The filters as the screen shows them: the period as days (yyyy-mm-dd), the rest as sent. */
export interface AuditFilterValues {
  from: string | null;
  to: string | null;
  actor: string | null;
  database: string | null;
  action: string | null;
  category: AuditCategory | null;
  outcome: AuditOutcome | null;
}

export type AuditFilterName = keyof AuditFilterValues;

/** The criteria a screen fixes, which the query string does not change. */
export type FixedAuditFilters = Partial<
  Pick<AuditFilters, "actor" | "database">
>;

const filterNames: AuditFilterName[] = [
  "from",
  "to",
  "actor",
  "database",
  "action",
  "category",
  "outcome",
];

const day = /^(\d{4})-(\d{2})-(\d{2})$/;

/** The instant a day starts at in the browser's time zone, `offset` days later; null for no day. */
function startOfDay(value: string | null, offset: number): string | null {
  const match = value === null ? null : day.exec(value);
  if (match === null) {
    return null;
  }
  const [, year = "", month = "", date = ""] = match;
  const start = new Date(
    Number(year),
    Number(month) - 1,
    Number(date) + offset,
  );
  return Number.isNaN(start.getTime()) ? null : start.toISOString();
}

function oneOf<T extends string>(
  value: string | null,
  labels: Record<T, unknown>,
): T | null {
  return value !== null && Object.hasOwn(labels, value) ? (value as T) : null;
}

/** The filters the host receives for what the screen shows. */
export function toAuditFilters(values: AuditFilterValues): AuditFilters {
  return {
    from: startOfDay(values.from, 0),
    // The last day is included: the period ends when the next day starts.
    to: startOfDay(values.to, 1),
    actor: values.actor,
    database: values.database,
    action: values.action,
    category: values.category,
    outcome: values.outcome,
  };
}

/** The filters in the page's query string, with the screen's fixed criteria over them. */
export function useAuditFilters(fixed: FixedAuditFilters) {
  const [params, setParams] = useSearchParams();
  const read = (name: AuditFilterName) => {
    const value = params.get(name)?.trim() ?? "";
    return value === "" ? null : value;
  };
  const values: AuditFilterValues = {
    from: day.test(read("from") ?? "") ? read("from") : null,
    to: day.test(read("to") ?? "") ? read("to") : null,
    actor: fixed.actor ?? read("actor"),
    database: fixed.database ?? read("database"),
    action: read("action"),
    category: oneOf(read("category"), categoryLabels),
    outcome: oneOf(read("outcome"), outcomeLabels),
  };
  const isFixed = (name: AuditFilterName) =>
    (name === "actor" && fixed.actor !== undefined) ||
    (name === "database" && fixed.database !== undefined);

  const set = (name: AuditFilterName, value: string | null) => {
    setParams(
      (current) => {
        const next = new URLSearchParams(current);
        if (value === null || value.trim() === "") {
          next.delete(name);
        } else {
          next.set(name, value.trim());
        }
        return next;
      },
      { replace: true },
    );
  };
  const clear = () => {
    setParams(
      (current) => {
        const next = new URLSearchParams(current);
        for (const name of filterNames) {
          next.delete(name);
        }
        return next;
      },
      { replace: true },
    );
  };
  const filtered = filterNames.some(
    (name) => !isFixed(name) && values[name] !== null,
  );

  return { values, filters: toAuditFilters(values), set, clear, filtered };
}
