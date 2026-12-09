import type { AutoApproval, Policy } from "../api/access";
import type { AccessProfile } from "../api/inventory";
import { profileOrder } from "../inventory/labels";

// Durations cross the wire as .NET constant TimeSpan strings ("08:00:00", "7.00:00:00");
// the screens handle them as whole minutes.

/** The shortest duration a request or a policy may name: 15 minutes. */
export const minimumMinutes = 15;
/** The longest: 90 days. */
export const maximumMinutes = 90 * 24 * 60;

const minutesPerHour = 60;
const minutesPerDay = 24 * minutesPerHour;
const timeSpan = /^(?:(\d+)\.)?(\d{1,2}):(\d{2}):(\d{2})(?:\.\d+)?$/;

/** The whole minutes of a TimeSpan string (seconds are dropped); NaN when it is not one. */
export function parseDuration(value: string): number {
  const match = timeSpan.exec(value);
  if (match === null) {
    return Number.NaN;
  }
  const [, days = "0", hours = "0", minutes = "0"] = match;
  return (
    Number(days) * minutesPerDay +
    Number(hours) * minutesPerHour +
    Number(minutes)
  );
}

/** The TimeSpan string of whole minutes: "08:00:00", "1.12:30:00". */
export function formatDuration(totalMinutes: number): string {
  const minutes = Math.round(totalMinutes);
  const days = Math.floor(minutes / minutesPerDay);
  const hours = Math.floor((minutes % minutesPerDay) / minutesPerHour);
  const rest = minutes % minutesPerHour;
  const clock = `${pad(hours)}:${pad(rest)}:00`;
  return days > 0 ? `${String(days)}.${clock}` : clock;
}

/** A duration for people: "8 hours", "1 day 12 hours", "45 minutes". */
export function describeDuration(value: string | number): string {
  const total = typeof value === "number" ? value : parseDuration(value);
  if (Number.isNaN(total)) {
    return String(value);
  }
  const days = Math.floor(total / minutesPerDay);
  const hours = Math.floor((total % minutesPerDay) / minutesPerHour);
  const minutes = total % minutesPerHour;
  const parts = [
    unit(days, "day"),
    unit(hours, "hour"),
    unit(minutes, "minute"),
  ].filter((part) => part !== "");
  return parts.length === 0 ? "0 minutes" : parts.join(" ");
}

/** Whether `profile` is no wider than `upTo`, in the order read < write < admin. */
export function isWithin(profile: AccessProfile, upTo: AccessProfile): boolean {
  return profileOrder.indexOf(profile) <= profileOrder.indexOf(upTo);
}

/** Whether a policy approves this profile for this many minutes alone, at once. */
export function approvesAlone(
  policy: Policy,
  profile: AccessProfile,
  minutes: number,
): boolean {
  const auto: AutoApproval | null = policy.autoApproval;
  return (
    auto !== null &&
    isWithin(profile, auto.upTo) &&
    minutes <= parseDuration(auto.maxDuration)
  );
}

/** A unit for a duration input, and how many minutes it holds. */
export type DurationUnit = "hours" | "days";

export const unitMinutes: Record<DurationUnit, number> = {
  hours: minutesPerHour,
  days: minutesPerDay,
};

/** A duration as people type it: an amount of hours or days. */
export interface DurationValue {
  amount: number | string;
  unit: DurationUnit;
}

/** The value that shows these minutes in the unit that reads best: days when they make whole days. */
export function durationValue(minutes: number): DurationValue {
  const unit: DurationUnit =
    minutes > 0 && minutes % minutesPerDay === 0 ? "days" : "hours";
  return { amount: minutes / unitMinutes[unit], unit };
}

/** The whole minutes of a typed duration, or NaN when nothing valid is typed. */
export function minutesOf(value: DurationValue): number {
  if (value.amount === "") {
    return Number.NaN;
  }
  const amount = Number(value.amount);
  return Number.isFinite(amount)
    ? Math.round(amount * unitMinutes[value.unit])
    : Number.NaN;
}

/** Why a duration of these minutes is out of bounds, or null when it is within them. */
export function durationError(minutes: number, longest: number): string | null {
  if (Number.isNaN(minutes)) {
    return "Give a duration.";
  }
  if (minutes < minimumMinutes) {
    return `At least ${describeDuration(minimumMinutes)}.`;
  }
  if (minutes > longest) {
    return `At most ${describeDuration(longest)}.`;
  }
  return null;
}

function pad(value: number): string {
  return String(value).padStart(2, "0");
}

function unit(count: number, name: string): string {
  if (count === 0) {
    return "";
  }
  return `${String(count)} ${name}${count === 1 ? "" : "s"}`;
}
