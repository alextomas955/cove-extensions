import { describe, expect, it } from "vitest";

import { describeInstant } from "./relativeTimeLogic";

// Hand-transcribed. A boundary read off the module's own constant would always agree with it.
const A_DAY_MS = 24 * 60 * 60 * 1000;
const A_MINUTE_MS = 60 * 1000;

const NOW = Date.parse("2026-06-24T12:00:00Z");

function agoIso(ago: number): string {
  return new Date(NOW - ago).toISOString();
}

describe("the day boundary", () => {
  it("renders a time just inside a day as a relative age", () => {
    expect(describeInstant(agoIso(A_DAY_MS - A_MINUTE_MS), NOW)).toBe("23 hours ago");
  });

  it("renders a time just outside a day as a date", () => {
    // The month names are transcribed and the day comes from `Date`, so the expectation is
    // independent of the module and holds in any timezone.
    const at = new Date(NOW - A_DAY_MS);
    const months = [
      "Jan",
      "Feb",
      "Mar",
      "Apr",
      "May",
      "Jun",
      "Jul",
      "Aug",
      "Sep",
      "Oct",
      "Nov",
      "Dec",
    ];
    expect(describeInstant(agoIso(A_DAY_MS), NOW)).toBe(
      `${String(at.getDate())} ${months[at.getMonth()]} ${String(at.getFullYear())}`,
    );
  });
});

describe("the relative forms", () => {
  it("reads under a minute as just now", () => {
    expect(describeInstant(agoIso(59 * 1000), NOW)).toBe("just now");
  });

  // The copy does not pluralise "min".
  it("counts minutes in the specification's own spelling", () => {
    expect(describeInstant(agoIso(A_MINUTE_MS), NOW)).toBe("1 min ago");
    expect(describeInstant(agoIso(4 * A_MINUTE_MS), NOW)).toBe("4 min ago");
  });

  it("counts hours, singular and plural", () => {
    expect(describeInstant(agoIso(60 * A_MINUTE_MS), NOW)).toBe("1 hour ago");
    expect(describeInstant(agoIso(3 * 60 * A_MINUTE_MS), NOW)).toBe("3 hours ago");
  });

  // A clock a few seconds ahead is the ordinary cause, and a negative age is not worth reporting.
  it("reads an instant in the future as just now", () => {
    expect(describeInstant(agoIso(-30 * 1000), NOW)).toBe("just now");
  });
});

describe("a value that is not an instant", () => {
  it("is reported as unreadable rather than rendered as a date", () => {
    expect(describeInstant("not a date", NOW)).toBeNull();
  });
});
