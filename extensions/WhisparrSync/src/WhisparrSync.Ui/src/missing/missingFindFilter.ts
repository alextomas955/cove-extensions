/** This tab's view in the shapes Cove's own list toolbar takes, and back. */
import type { CriterionDefinition, FindFilter } from "@cove/runtime/components";

import type { MissingFacetMenu } from "../wire";
import { SORT_BY_RELEASE_DATE, SORT_BY_TITLE } from "./missingCopy";
import type { MissingView } from "./missingUrlLogic";

const RELEASE = "release";
const TITLE = "title";

export const SORT_OPTIONS = [
  { value: RELEASE, label: SORT_BY_RELEASE_DATE },
  { value: TITLE, label: SORT_BY_TITLE },
];

export function findFilterOf({ q, page, perPage, sort }: MissingView): FindFilter {
  const [field, direction] = (sort ?? "").split("-");
  return {
    q,
    page,
    perPage,
    sort: field === TITLE ? TITLE : RELEASE,
    direction: direction === "asc" ? "asc" : "desc",
  };
}

/** It carries no facet. */
export function viewChangeOf(filter: FindFilter): Partial<MissingView> {
  const { q = "", page = 1, perPage, sort = RELEASE, direction = "desc" } = filter;
  return {
    q,
    page,
    ...(perPage === undefined ? {} : { perPage }),
    sort: sort === RELEASE && direction === "desc" ? null : `${sort}-${direction}`,
  };
}

export function objectFilterOf(filters: MissingView["filters"]): Record<string, unknown> {
  return Object.fromEntries(
    Object.entries(filters).map(([key, value]) => [key, { modifier: "EQUALS", value }]),
  );
}

/** A criterion with no value is dropped. */
export function filtersOf(objectFilter: Record<string, unknown>): MissingView["filters"] {
  const filters: Record<string, string> = {};
  for (const [key, criterion] of Object.entries(objectFilter)) {
    if (typeof criterion !== "object" || criterion === null || !("value" in criterion)) continue;
    const { value } = criterion;
    if (typeof value === "string" && value !== "") filters[key] = value;
  }
  return filters;
}

/** One per facet menu, and one per facet in force that has no menu, so its chip can be removed. */
export function criteriaFor(
  menus: readonly MissingFacetMenu[],
  filters: MissingView["filters"],
): CriterionDefinition[] {
  const unlisted = Object.keys(filters)
    .filter((key) => !menus.some((menu) => menu.key === key))
    .map((key) => ({ key, label: capitalized(key), values: [] }));

  return [...menus, ...unlisted].map(({ key, label, values }) => ({
    id: key,
    label,
    type: "enum",
    filterKey: key,
    modifiers: ["EQUALS"],
    options: values.map((value) => ({ value: value.value, label: value.label })),
  }));
}

function capitalized(word: string): string {
  return word.charAt(0).toUpperCase() + word.slice(1);
}
