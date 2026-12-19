/**
 * The choice a selection bar's handler opens over the selected entities, and the sentence it states
 * there when the route refuses to start the run.
 */
import { createElement, useEffect, useState } from "react";
import { presentOverlay, type StatusKind } from "@cove-extensions/ui-shared";

import { isSetupRefusal, readSetupReadiness } from "../lib/useSetupReadiness";
import { ProblemError } from "../lib/wireErrors";
import {
  batchSearchIsOverTheBoundSentence,
  BULK_CLOSE,
  bulkSelectionIsOverTheBoundSentence,
  RUN_WAS_NOT_STARTED,
  selectionPanelName,
  SETUP_INCOMPLETE_REFUSED,
  SETUP_IS_BEING_CHECKED,
} from "./copy";
import { ChoiceOverlay, type ChoiceRow } from "./ChoiceOverlay";
import { PortaledConfirm } from "./PortaledConfirm";

// Cove's list page wraps its selection bar in this class. The handler is called with no event, so
// the button that still holds focus is the only trace of which control opened the panel.
const SELECTION_BAR = ".list-page-selection-anchor";

/** The rectangle of the selection-bar button that was pressed, or undefined to centre the panel. */
function pressedSelectionButton(): DOMRect | undefined {
  const active = document.activeElement;
  if (!(active instanceof HTMLButtonElement) || active.closest(SELECTION_BAR) === null) {
    return undefined;
  }
  return active.getBoundingClientRect();
}

/**
 * Offers `rows` over a selection of `count`, or states `reason` with nothing to choose when there
 * are none.
 *
 * @param kind the tone `reason` is stated in
 * @returns the chosen row, or null when the reader leaves without choosing
 */
export function chooseForSelection<TRow extends ChoiceRow>(
  rows: readonly TRow[],
  count: number,
  reason: string | null,
  kind: StatusKind = "warning",
): Promise<TRow | null> {
  const anchor = pressedSelectionButton();
  return presentOverlay<TRow>((finish) =>
    createElement(ChoiceOverlay<TRow>, {
      name: selectionPanelName(count),
      rows,
      notice: reason === null ? null : { kind, sentence: reason },
      closeLabel: BULK_CLOSE,
      onChoose: finish,
      anchor,
    }),
  );
}

// The panel opens at once and states that the setup is being read. It stays mounted when the
// answer arrives, so a refusal lands in the live region the reader already has.
function ChoiceOnceSetUp<TRow extends ChoiceRow>({
  rows,
  count,
  anchor,
  onChoose,
}: Readonly<{
  rows: readonly TRow[];
  count: number;
  anchor: DOMRect | undefined;
  onChoose: (row: TRow | null) => void;
}>) {
  // Undefined until the setup has answered.
  const [setupReason, setSetupReason] = useState<string | null | undefined>(undefined);

  useEffect(() => {
    let mounted = true;
    void readSetupReadiness().then((reason) => {
      if (mounted) setSetupReason(reason);
    });
    return () => {
      mounted = false;
    };
  }, []);

  const reading = setupReason === undefined;
  let notice = null;
  if (reading) notice = { kind: "muted" as const, sentence: SETUP_IS_BEING_CHECKED };
  else if (setupReason !== null) notice = { kind: "warning" as const, sentence: setupReason };

  return createElement(ChoiceOverlay<TRow>, {
    name: selectionPanelName(count),
    rows: setupReason === null ? rows : [],
    notice,
    busy: reading,
    closeLabel: BULK_CLOSE,
    onChoose,
    anchor,
  });
}

/**
 * Offers `rows` over a selection of `count` once every setup check passes. While one fails, states
 * why with nothing to choose.
 *
 * @returns the chosen row, or null when the reader leaves without choosing
 */
export function chooseOnceSetUp<TRow extends ChoiceRow>(
  rows: readonly TRow[],
  count: number,
): Promise<TRow | null> {
  const anchor = pressedSelectionButton();
  return presentOverlay<TRow>((finish) =>
    createElement(ChoiceOnceSetUp<TRow>, { rows, count, anchor, onChoose: finish }),
  );
}

/**
 * Asks the reader to confirm the row they chose, stating `message`. A second overlay after the
 * chooser has resolved, rather than a dialog inside it: a selection-bar handler owns no React tree.
 *
 * @param destructive true where the action starts downloads or cannot be undone from Cove
 * @returns true when the reader confirms
 */
export async function confirmChoice(
  label: string,
  message: string,
  destructive: boolean,
): Promise<boolean> {
  const answer = await presentOverlay<true>((finish) =>
    createElement(PortaledConfirm, {
      label,
      message,
      destructive,
      onConfirm: () => {
        finish(true);
      },
      onCancel: () => {
        finish(null);
      },
    }),
  );

  return answer === true;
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
