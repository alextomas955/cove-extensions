import { describe, expect, it } from "vitest";

import { PERFORMER } from "../common/lib/testMissing";
import {
  criteriaFor,
  filtersOf,
  findFilterOf,
  objectFilterOf,
  viewChangeOf,
} from "./missingFindFilter";
import { readMissingView } from "./missingUrlLogic";

describe("an ordering in the address and in Cove's two sort controls", () => {
  it.each([
    ["", "release", "desc", null],
    ["wsmSort=release-desc", "release", "desc", null],
    ["wsmSort=release-asc", "release", "asc", "release-asc"],
    ["wsmSort=title-asc", "title", "asc", "title-asc"],
    ["wsmSort=title-desc", "title", "desc", "title-desc"],
    ["wsmSort=nonsense", "release", "desc", null],
  ])("opens %o as %s, %s", (address, sort, direction, written) => {
    const filter = findFilterOf(readMissingView(address));

    expect(filter).toMatchObject({ sort, direction });
    expect(viewChangeOf(filter).sort).toBe(written);
  });
});

describe("a filter from Cove's toolbar", () => {
  it("clears the search when Cove leaves it out, and names no facet", () => {
    expect(viewChangeOf({ page: 2, perPage: 60, sort: "title", direction: "asc" })).toEqual({
      q: "",
      page: 2,
      perPage: 60,
      sort: "title-asc",
    });
  });
});

describe("a facet value as a criterion of Cove's filter dialog", () => {
  it("survives the way there and back", () => {
    const filters = { performer: "p-1", tag: "Outdoor" };

    expect(filtersOf(objectFilterOf(filters))).toEqual(filters);
  });

  it("is dropped while the reader has picked no value", () => {
    expect(filtersOf({ tag: { modifier: "EQUALS", value: "" }, performer: undefined })).toEqual({});
  });

  it("takes one value, out of the ones the list has", () => {
    expect(criteriaFor([PERFORMER], {})).toEqual([
      {
        id: "performer",
        label: "Performer",
        type: "enum",
        filterKey: "performer",
        modifiers: ["EQUALS"],
        options: [
          { value: "p-1", label: "Ada Byron" },
          { value: "p-2", label: "Grace Hopper" },
        ],
      },
    ]);
  });

  // The list stops offering Status once every scene is in one state. The chip still has to be there
  // to remove.
  it("keeps a criterion for a facet in force that the list no longer offers", () => {
    const criteria = criteriaFor([PERFORMER], { performer: "p-1", status: "unmonitored" });

    expect(criteria.map(({ filterKey, label }) => [filterKey, label])).toEqual([
      ["performer", "Performer"],
      ["status", "Status"],
    ]);
  });
});
