import { describe, expect, it } from "vitest";

import { readMissingView, writeMissingView, type MissingView } from "./missingUrlLogic";

const DEFAULT_VIEW: MissingView = { q: "", page: 1, sort: null, filters: {} };

// The keys the host deletes from the address on every tab change. Transcribed by hand from
// `LIST_URL_MANAGED_KEYS` in the host's own list URL hook; a list read from the host at test time
// would agree with whatever it says and stop reporting a collision.
const LIST_URL_MANAGED_KEYS = [
  "q",
  "page",
  "perPage",
  "sort",
  "direction",
  "sorts",
  "view",
  "viewMode",
  "filters",
  "seed",
  "searchMode",
];

describe("this tab's keys survive arriving on it", () => {
  it("writes keys that collide with none the host deletes on a tab change", () => {
    const written = writeMissingView("", { q: "beach", page: 2, sort: "a", filters: { k: "v" } });
    const keys = [...new URLSearchParams(written).keys()];

    expect(keys).toEqual(["wsmQ", "wsmPage", "wsmSort", "wsmFilters"]);
    for (const key of keys) {
      expect(LIST_URL_MANAGED_KEYS, key).not.toContain(key);
    }
  });
});

describe("a view survives the round trip", () => {
  it("carries every field back", () => {
    const view: MissingView = {
      q: "beach",
      page: 7,
      sort: "date_desc",
      filters: { performer: "abc-123", year: "2019" },
    };

    expect(readMissingView(writeMissingView("", view))).toEqual(view);
  });

  it("carries a filter value holding the separators it encodes with", () => {
    const view: MissingView = {
      q: "",
      page: 1,
      sort: null,
      filters: { "odd:key": "a,b:c" },
    };

    expect(readMissingView(writeMissingView("", view))).toEqual(view);
  });

  it("reads an address carrying none of its keys as the default view", () => {
    expect(readMissingView("")).toEqual(DEFAULT_VIEW);
    expect(readMissingView("?page=3&sort=title")).toEqual(DEFAULT_VIEW);
  });
});

describe("a field at its default is absent rather than blank", () => {
  it("writes none of its keys for the default view", () => {
    expect(writeMissingView("", DEFAULT_VIEW)).toBe("");
  });

  it("drops a key whose field returns to its default", () => {
    const written = writeMissingView("", { q: "beach", page: 4, sort: "a", filters: { k: "v" } });

    const cleared = writeMissingView(written, DEFAULT_VIEW);

    expect(cleared).toBe("");
  });
});

describe("a key this tab does not own is left alone", () => {
  it("preserves an unrecognised key already in the address", () => {
    const written = writeMissingView("tab=whisparr-missing", {
      ...DEFAULT_VIEW,
      page: 2,
    });

    expect(new URLSearchParams(written).get("tab")).toBe("whisparr-missing");
    expect(new URLSearchParams(written).get("wsmPage")).toBe("2");
  });
});

describe("a hand-edited address shows the catalogue rather than an error", () => {
  it("reads a page that is not a whole number above zero as the first page", () => {
    for (const raw of ["0", "-3", "2.5", "banana", ""]) {
      expect(readMissingView(`wsmPage=${raw}`).page).toBe(1);
    }
  });

  it("leaves out a filter value cut short and keeps the rest", () => {
    expect(readMissingView("wsmFilters=year%3A2024%2Ctag%3A50%25").filters).toEqual({
      year: "2024",
    });
  });
});
