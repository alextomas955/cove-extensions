/**
 * The catalogue toolbar's rules: the count line, the ordering and facet menus, and what picking a
 * facet value produces.
 *
 * The ordering and facet rows come from the menus the provider served with the page, never from
 * the values on the loaded cards. The one row added is a facet value in force that the served menu
 * does not carry. An option the provider does not offer is absent rather than drawn disabled.
 */
import type { MissingFacetMenu, MissingSortOption } from "../wire";

// Long enough that a typed word costs one provider read, short enough that the count line does
// not sit reporting the previous search.
export const searchSettleDelayMs = 300;

export interface CountLineParts {
  readonly from: number;
  readonly to: number;
  /** How many scenes the page was drawn from, which is what a reader can page through. */
  readonly total: number;
  /** The total is a floor rather than a count, so the sentence renders it with a trailing plus. */
  readonly atCeiling: boolean;
}

/**
 * What the count line states, taken from the page the server answered.
 *
 * The figures are the page's own, never the number of cards on screen. The server subtracts what
 * the library holds and what the reader excluded over the whole catalogue before it pages, so the
 * total is what a reader could page through and the range is a window into it.
 */
export function countLineParts(view: {
  rangeFrom: number;
  rangeTo: number;
  catalogueSize: number;
  sizeIsLowerBound: boolean;
}): CountLineParts {
  const total = Math.max(0, view.catalogueSize);
  // An empty catalogue has no first position, and one provider answers one anyway.
  const from = total === 0 ? 0 : Math.max(0, view.rangeFrom);
  const to = total === 0 ? 0 : Math.max(from, view.rangeTo);
  return { from, to, total, atCeiling: total > 0 && view.sizeIsLowerBound };
}

/** One row of the ordering menu or of a facet menu. */
export interface MissingMenuRow {
  /** The opaque string the provider itself issued. */
  readonly value: string;
  readonly label: string;
  readonly selected: boolean;
}

/**
 * The ordering menu's rows. The options are the provider's own, so this decides nothing about
 * which orderings exist.
 *
 * @param inForce the ordering the page was read under, or null for the provider's own
 */
export function sortOptionsFor(
  sorts: readonly MissingSortOption[],
  inForce: string | null,
): readonly MissingMenuRow[] {
  return sorts.map((option) => ({
    value: option.value,
    label: option.label,
    selected: option.value === inForce,
  }));
}

/**
 * The rows to draw for one facet menu. A value in force the menu does not carry leads the rows,
 * named by its value, so a narrowing the served list does not name can still be cleared.
 *
 * @param inForce the value picked in this menu, or null where none is
 */
export function facetMenuRows(
  menu: MissingFacetMenu,
  inForce: string | null,
): readonly MissingMenuRow[] {
  const rows = menu.values.map((value) => ({
    value: value.value,
    label: value.label,
    selected: value.value === inForce,
  }));
  if (inForce === null || rows.some((row) => row.selected)) return rows;
  return [{ value: inForce, label: inForce, selected: true }, ...rows];
}

/**
 * The filter map after picking `value` in the menu keyed `key`.
 *
 * Picking the value already in force clears it. Nothing here decides whether a combination is
 * one the provider honours.
 *
 * @returns a new map; the one passed in is untouched
 */
export function toggleFacetValue(
  filters: Readonly<Record<string, string>>,
  key: string,
  value: string,
): Readonly<Record<string, string>> {
  const others = Object.fromEntries(Object.entries(filters).filter(([at]) => at !== key));
  return filters[key] === value ? others : { ...others, [key]: value };
}
