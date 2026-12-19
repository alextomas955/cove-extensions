/**
 * Text roles only this extension draws. The roles Renamer shares live in `@cove-extensions/ui-shared`.
 *
 * Class strings rather than components, because each role lands on more than one element type.
 */

/** The summary line of a `<details>` disclosure, as Cove draws its own. */
export const DISCLOSURE_SUMMARY_CLASS = "cursor-pointer text-sm text-secondary";

/** A dashed box that stands in for a list or a figure with nothing in it yet. */
export const EMPTY_STATE_CLASS =
  "rounded-xl border border-dashed border-border p-4 text-sm text-secondary";
