/**
 * The choice a selection bar's handler opens over the selected entities, and the sentence it states
 * there when the route refuses to start the run.
 */
import { createElement } from "react";
import { presentOverlay } from "@cove-extensions/ui-shared";

import { isSetupRefusal, readSetupReadiness } from "../lib/useSetupReadiness";
import { ProblemError } from "../lib/wireErrors";
import {
  batchSearchIsOverTheBoundSentence,
  BULK_CANCEL,
  BULK_CLOSE,
  bulkSelectionIsOverTheBoundSentence,
  RUN_WAS_NOT_STARTED,
  selectionMenuHeader,
  SETUP_INCOMPLETE_REFUSED,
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
 * Offers `rows` over a selection of `count` once every setup check passes. While one fails, states
 * why with nothing to choose.
 *
 * @returns the chosen row, or null when the reader leaves without choosing
 */
export async function chooseOnceSetUp<TRow extends ChoiceRow>(
  rows: readonly TRow[],
  count: number,
): Promise<TRow | null> {
  const setupReason = await readSetupReadiness();
  return chooseForSelection(setupReason === null ? rows : [], count, setupReason);
}

/**
 * The sentence stating why a selection route refused to start its run.
 *
 * Chosen on the code the answer names, never on its text: a refusal body can carry a full stack
 * trace. The bound is the one the route refused, so the sentence cannot name a limit the server
 * does not hold. A refusal naming no bound falls through: a number invented here would read as the
 * server's. A setup refusal names which check failed only in its text, so its sentence names none.
 */
export function selectionRefusalSentence(refusal: unknown): string {
  if (isSetupRefusal(refusal)) return SETUP_INCOMPLETE_REFUSED;
  if (!(refusal instanceof ProblemError)) return RUN_WAS_NOT_STARTED;
  if (refusal.max === null) return RUN_WAS_NOT_STARTED;

  switch (refusal.code) {
    case "TOO_MANY_IDS":
      return bulkSelectionIsOverTheBoundSentence(refusal.max);
    case "TOO_MANY_SEARCH_IDS":
      return batchSearchIsOverTheBoundSentence(refusal.max);
    default:
      return RUN_WAS_NOT_STARTED;
  }
}
