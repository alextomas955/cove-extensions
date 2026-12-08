import { describe, expect, it } from "vitest";

import { countLine } from "../common/ui/copy";
import type { MissingFacetMenu, MissingSortOption } from "../wire";
import {
  countLineParts,
  facetMenuRows,
  searchSettleDelayMs,
  sortOptionsFor,
  toggleFacetValue,
} from "./missingToolbarLogic";

// Provider responses recorded against the live services, transcribed rather than invented. The
// ceiling case cannot be produced by hand: it needs a set larger than the ten thousand rows
// ThePornDB will serve.
const RECORDED = {
  // ThePornDB, tag 70, forty a page: the reported total is a floor and page 251 re-serves page 250.
  thePornDbAtTheCeiling: {
    rangeFrom: 1,
    rangeTo: 40,
    catalogueSize: 10000,
    sizeIsLowerBound: true,
  },
  // ThePornDB, site 92, forty a page: 272 scenes, below the ceiling, so the total is exact.
  thePornDbBelowTheCeiling: {
    rangeFrom: 1,
    rangeTo: 40,
    catalogueSize: 272,
    sizeIsLowerBound: false,
  },
  // ThePornDB, site 92 filtered to 2017: one scene in the whole set.
  oneScene: { rangeFrom: 1, rangeTo: 1, catalogueSize: 1, sizeIsLowerBound: false },
  // ThePornDB, site 92, the page past the last: no rows and a null `from`.
  noScenes: { rangeFrom: 0, rangeTo: 0, catalogueSize: 0, sizeIsLowerBound: false },
} as const;

describe("the count line states the provider's figures", () => {
  it("marks a total the provider will not serve past", () => {
    const parts = countLineParts(RECORDED.thePornDbAtTheCeiling);

    expect(parts).toEqual({ from: 1, to: 40, total: 10000, atCeiling: true });
    expect(countLine(parts.from, parts.to, parts.total, parts.atCeiling)).toBe("1–40 of 10000+");
  });

  it("leaves an exact total unmarked", () => {
    const parts = countLineParts(RECORDED.thePornDbBelowTheCeiling);

    expect(parts.atCeiling).toBe(false);
    expect(countLine(parts.from, parts.to, parts.total, parts.atCeiling)).toBe("1–40 of 272");
  });

  it("renders a catalogue of one", () => {
    const parts = countLineParts(RECORDED.oneScene);

    expect(countLine(parts.from, parts.to, parts.total, parts.atCeiling)).toBe("1–1 of 1");
  });

  it("renders a catalogue of none without inventing a first position", () => {
    const parts = countLineParts(RECORDED.noScenes);

    expect(parts).toEqual({ from: 0, to: 0, total: 0, atCeiling: false });
    expect(countLine(parts.from, parts.to, parts.total, parts.atCeiling)).toBe("0–0 of 0");
  });

  it("does not mark an empty catalogue as a floor", () => {
    expect(countLineParts({ ...RECORDED.noScenes, sizeIsLowerBound: true }).atCeiling).toBe(false);
  });
});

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

// Every value the source reported.
const YEAR: MissingFacetMenu = {
  key: "year",
  label: "Year",
  reportedValueCount: 2,
  values: [
    { value: "2024", label: "2024" },
    { value: "2023", label: "2023" },
  ],
};

// Part of what the source reported, because the source serves one page.
const PERFORMER: MissingFacetMenu = {
  key: "performer",
  label: "Performer",
  reportedValueCount: 400,
  values: [
    { value: "p-1", label: "Ada Byron" },
    { value: "p-2", label: "Grace Hopper" },
  ],
};

describe("a menu is the provider's own", () => {
  it("draws a row for every value the provider offered and synthesises none", () => {
    expect(facetMenuRows(YEAR, null).map((row) => row.value)).toEqual(["2024", "2023"]);
  });

  it("draws every delivered value of a bounded menu too", () => {
    expect(facetMenuRows(PERFORMER, null).map((row) => row.value)).toEqual(["p-1", "p-2"]);
  });

  it("draws nothing for a menu the provider filled with nothing", () => {
    expect(facetMenuRows({ ...YEAR, values: [] }, null)).toEqual([]);
  });

  it("marks the value in force and no other", () => {
    const marked = facetMenuRows(YEAR, "2023").filter((row) => row.selected);
    expect(marked.map((row) => row.value)).toEqual(["2023"]);
  });
});

describe("picking a value produces the next filter map", () => {
  it("adds a value the map does not carry", () => {
    expect(toggleFacetValue({}, "year", "2024")).toEqual({ year: "2024" });
  });

  it("clears the value already in force", () => {
    expect(toggleFacetValue({ year: "2024" }, "year", "2024")).toEqual({});
  });

  it("replaces one value of a menu with another", () => {
    expect(toggleFacetValue({ year: "2024" }, "year", "2023")).toEqual({ year: "2023" });
  });

  it("leaves every other menu's value where it was, so filters combine", () => {
    expect(toggleFacetValue({ performer: "p-1" }, "year", "2024")).toEqual({
      performer: "p-1",
      year: "2024",
    });
  });

  it("leaves the map it was given as it found it", () => {
    const filters = { year: "2024" };
    toggleFacetValue(filters, "year", "2023");
    expect(filters).toEqual({ year: "2024" });
  });
});

describe("a value in force the menu does not carry is still a row", () => {
  it("leads the rows with it, marked and named by its value, so it can be unpicked", () => {
    const rows = facetMenuRows(PERFORMER, "p-99");

    expect(rows.map((row) => row.label)).toEqual(["p-99", "Ada Byron", "Grace Hopper"]);
    expect(rows.filter((row) => row.selected).map((row) => row.value)).toEqual(["p-99"]);
  });

  it("adds no second row for one the menu already carries", () => {
    const rows = facetMenuRows(PERFORMER, "p-2");

    expect(rows.map((row) => row.value)).toEqual(["p-1", "p-2"]);
  });
});
