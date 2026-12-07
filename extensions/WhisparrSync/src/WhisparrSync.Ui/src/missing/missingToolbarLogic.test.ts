import { describe, expect, it } from "vitest";

import type { MissingSortOption } from "../wire";
import { searchSettleDelayMs, sortOptionsFor } from "./missingToolbarLogic";

// Transcribed by hand. A list read from the module under test would agree with whatever it says.
const SORTS: MissingSortOption[] = [
  { value: "DATE-DESC", label: "Newest first" },
  { value: "DATE-ASC", label: "Oldest first" },
  { value: "TITLE-ASC", label: "Title A–Z" },
];

// A metadata source with no title ordering.
const NO_TITLE_SORTS: MissingSortOption[] = [
  { value: "date_desc", label: "Newest first" },
  { value: "date_asc", label: "Oldest first" },
];

describe("the ordering menu is the provider's own", () => {
  it("offers exactly the options the page answered", () => {
    expect(sortOptionsFor(SORTS, null).map((row) => row.value)).toEqual([
      "DATE-DESC",
      "DATE-ASC",
      "TITLE-ASC",
    ]);
  });

  it("invents no title ordering for a source that declares none", () => {
    const labels = sortOptionsFor(NO_TITLE_SORTS, null).map((row) => row.label);
    expect(labels).toEqual(["Newest first", "Oldest first"]);
  });

  it("offers nothing at all for a page carrying no orderings", () => {
    expect(sortOptionsFor([], null)).toEqual([]);
  });

  it("marks the ordering in force and no other", () => {
    const selected = sortOptionsFor(SORTS, "DATE-ASC").filter((row) => row.selected);
    expect(selected.map((row) => row.value)).toEqual(["DATE-ASC"]);
  });

  it("marks nothing when the page names no ordering", () => {
    expect(sortOptionsFor(SORTS, null).some((row) => row.selected)).toBe(false);
  });

  it("marks the ordering the answered page reports, so a first load names one", () => {
    // The address carries no ordering on a first load; the page reports the one it was read under.
    const named = sortOptionsFor(SORTS, "DATE-DESC").filter((row) => row.selected);
    expect(named.map((row) => row.label)).toEqual(["Newest first"]);
  });
});

describe("typing settles before the address is rewritten", () => {
  it("waits a positive number of milliseconds", () => {
    expect(searchSettleDelayMs).toBeGreaterThan(0);
    expect(Number.isFinite(searchSettleDelayMs)).toBe(true);
  });
});
