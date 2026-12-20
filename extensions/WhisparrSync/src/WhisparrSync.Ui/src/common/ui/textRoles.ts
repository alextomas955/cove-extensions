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

/**
 * A link inside running text. Underlined at rest, as Cove's own links inside running text are: the
 * accent alone is too close to the text's own colour to mark a link.
 */
export const IN_TEXT_LINK_CLASS =
  "text-accent underline decoration-accent/40 underline-offset-4 hover:text-accent/80";
