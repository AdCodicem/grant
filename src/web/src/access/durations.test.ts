import { describe, expect, it } from "vitest";

import {
  approvesAlone,
  describeDuration,
  durationError,
  durationValue,
  formatDuration,
  minutesOf,
  parseDuration,
} from "./durations";

describe("durations", () => {
  it("reads .NET constant TimeSpan strings as whole minutes", () => {
    expect(parseDuration("00:15:00")).toBe(15);
    expect(parseDuration("08:00:00")).toBe(480);
    expect(parseDuration("1.00:00:00")).toBe(1440);
    expect(parseDuration("7.12:30:00")).toBe(7 * 1440 + 12 * 60 + 30);
    expect(parseDuration("90.00:00:00.0000000")).toBe(90 * 1440);
    expect(parseDuration("eight hours")).toBeNaN();
  });

  it("writes whole minutes as .NET constant TimeSpan strings", () => {
    expect(formatDuration(15)).toBe("00:15:00");
    expect(formatDuration(480)).toBe("08:00:00");
    expect(formatDuration(1440)).toBe("1.00:00:00");
    expect(formatDuration(36 * 60 + 30)).toBe("1.12:30:00");
    expect(formatDuration(90 * 1440)).toBe("90.00:00:00");
  });

  it("describes durations for people", () => {
    expect(describeDuration("08:00:00")).toBe("8 hours");
    expect(describeDuration("1.00:00:00")).toBe("1 day");
    expect(describeDuration("1.01:01:00")).toBe("1 day 1 hour 1 minute");
    expect(describeDuration(45)).toBe("45 minutes");
    expect(describeDuration(0)).toBe("0 minutes");
    expect(describeDuration("soon")).toBe("soon");
  });

  it("types durations in the unit that reads best", () => {
    expect(durationValue(480)).toEqual({ amount: 8, unit: "hours" });
    expect(durationValue(2880)).toEqual({ amount: 2, unit: "days" });
    expect(durationValue(15)).toEqual({ amount: 0.25, unit: "hours" });
    expect(minutesOf({ amount: 1.5, unit: "hours" })).toBe(90);
    expect(minutesOf({ amount: "2", unit: "days" })).toBe(2880);
    expect(minutesOf({ amount: "", unit: "days" })).toBeNaN();
    // A number input passes what is typed so far, which may not be a number yet.
    expect(minutesOf({ amount: "-", unit: "hours" })).toBeNaN();
  });

  it("bounds durations between 15 minutes and the longest", () => {
    expect(durationError(Number.NaN, 480)).toBe("Give a duration.");
    expect(durationError(10, 480)).toBe("At least 15 minutes.");
    expect(durationError(600, 480)).toBe("At most 8 hours.");
    expect(durationError(480, 480)).toBeNull();
  });

  it("approves alone up to the profile and the duration of the auto-approval", () => {
    const policy = {
      approvals: 1,
      maxDuration: "7.00:00:00",
      autoApproval: { upTo: "write" as const, maxDuration: "1.00:00:00" },
    };

    expect(approvesAlone(policy, "read", 60)).toBe(true);
    expect(approvesAlone(policy, "write", 1440)).toBe(true);
    expect(approvesAlone(policy, "write", 1441)).toBe(false);
    expect(approvesAlone(policy, "admin", 60)).toBe(false);
    expect(approvesAlone({ ...policy, autoApproval: null }, "read", 15)).toBe(
      false,
    );
  });
});
