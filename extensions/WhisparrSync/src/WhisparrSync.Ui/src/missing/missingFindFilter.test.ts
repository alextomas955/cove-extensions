import { describe, expect, it } from "vitest";

import { PERFORMER, YEAR } from "../common/lib/testAnswers";
import {
  criteriaFor,
  filtersOf,
  findFilterOf,
  objectFilterOf,
  viewChangeOf,
} from "./missingFindFilter";
import { readMissingView } from "./missingView";

describe("an ordering in the address and in Cove's two sort controls", () =>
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
  }));

describe("a filter from Cove's toolbar", () =>
  it("clears the search when Cove leaves it out, and names no facet", () =>
    expect(viewChangeOf({ page: 2, perPage: 60, sort: "title", direction: "asc" })).toEqual({
      q: "",
      page: 2,
      perPage: 60,
      sort: "title-asc",
    })));

describe("a facet value as a criterion of Cove's filter dialog", () => {
  it("survives the way there and back", () => {
    const filters = { performer: "p-1", tag: "Outdoor" };

    expect(filtersOf(objectFilterOf(filters))).toEqual(filters);
  });

  it("is dropped while the reader has picked no value", () =>
    expect(filtersOf({ tag: { modifier: "EQUALS", value: "" }, performer: undefined })).toEqual(
      {},
    ));

  it("takes one value, out of the ones the list has", () =>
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
    ]));

  // The list stops offering Status once every scene is in one state, and the chip still has to be
  // removable.
  it("keeps a criterion for a facet in force that the list no longer offers", () => {
    const criteria = criteriaFor([PERFORMER], { performer: "p-1", status: "unmonitored" });

    expect(criteria.map(({ filterKey, label }) => [filterKey, label])).toEqual([
      ["performer", "Performer"],
      ["status", "Status"],
    ]);
  });

  it("leaves the studio to the filter that the tab draws, offered or in force", () => {
    const studio = { key: "studio", label: "Studio", values: [{ value: "s-1", label: "Arbor" }] };

    expect(criteriaFor([studio, YEAR], {}).map(({ filterKey }) => filterKey)).toEqual(["year"]);
    expect(criteriaFor([], { studio: "s-1" })).toEqual([]);
  });

  it("lists the years as the server orders them, and keeps one with no scene left", () => {
    expect(criteriaFor([PERFORMER, YEAR], {}).at(-1)).toMatchObject({
      filterKey: "year",
      options: [{ label: "2024" }, { label: "2023" }],
    });
    expect(criteriaFor([PERFORMER], { year: "2022" }).at(-1)).toMatchObject({
      filterKey: "year",
      label: "Year",
    });
  });

  // The server offers Excluded only while a scene is excluded, and Cove's chip names the option.
  it("keeps the status in force as an option the list no longer offers", () => {
    const menu = {
      key: "status",
      label: "Status",
      values: [
        { value: "monitored", label: "Monitored" },
        { value: "unmonitored", label: "Unmonitored" },
      ],
    };
    const excluded = { value: "excluded", label: "Excluded" };
    const options = (values: typeof menu.values, status: string) =>
      criteriaFor([{ ...menu, values }], { status })[0]?.options;

    expect(options(menu.values, "excluded")).toEqual([...menu.values, excluded]);
    expect(options([...menu.values, excluded], "excluded")).toEqual([...menu.values, excluded]);
    expect(criteriaFor([], { status: "excluded" })[0]?.options).toEqual([excluded]);
    expect(options(menu.values, "monitored")).toEqual(menu.values);
  });
});
