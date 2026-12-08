/**
 * The choice a selection bar's handler opens over the selected entities, and the sentence it states
 * there when the route refuses to start the run.
 */
import { createElement } from "react";
import { presentOverlay } from "@cove-extensions/ui-shared";

import { ProblemError } from "../lib/wireErrors";
import {
  batchSearchIsOverTheBoundSentence,
  BULK_CANCEL,
  BULK_CLOSE,
  bulkSelectionIsOverTheBoundSentence,
  RUN_WAS_NOT_STARTED,
  selectionMenuHeader,
} from "./copy";
import { ChoiceOverlay, type ChoiceRow } from "./ChoiceOverlay";

/**
 * Offers `rows` over a selection of `count`, or states `reason` with nothing to choose when there
 * are none.
 *
 * @returns the chosen row, or null when the reader leaves without choosing
 */
export function chooseForSelection<TRow extends ChoiceRow>(
  rows: readonly TRow[],
  count: number,
  reason: string | null,
): Promise<TRow | null> {
  return presentOverlay<TRow>((finish) =>
    createElement(ChoiceOverlay<TRow>, {
      header: selectionMenuHeader(count),
      reason,
      rows,
      cancelLabel: BULK_CANCEL,
      closeLabel: BULK_CLOSE,
      onChoose: finish,
    }),
  );
}

/**
 * The sentence stating why a selection route refused to start its run.
 *
 * Chosen on the code the answer names, never on its text: a refusal body can carry a full stack
 * trace. The bound is the one the route refused, so the sentence cannot name a limit the server
 * does not hold. A refusal naming no bound falls through: a number invented here would read as the
 * server's.
 */
export function selectionRefusalSentence(refusal: unknown): string {
  if (!(refusal instanceof ProblemError) || refusal.max === null) return RUN_WAS_NOT_STARTED;

  switch (refusal.code) {
    case "TOO_MANY_IDS":
      return bulkSelectionIsOverTheBoundSentence(refusal.max);
    case "TOO_MANY_SEARCH_IDS":
      return batchSearchIsOverTheBoundSentence(refusal.max);
    default:
      return RUN_WAS_NOT_STARTED;
  }
}
