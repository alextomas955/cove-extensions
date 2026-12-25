/**
 * The choice a selection bar's handler opens over the selected entities, and the sentence it states
 * there when the route refuses to start the run.
 */
import { createElement, useEffect, useState } from "react";
import { presentOverlay } from "@cove-extensions/ui-shared";

import {
  isSetupRefusal,
  readSetupReadiness,
  type SelectionReadiness,
} from "../lib/useSetupReadiness";
import { ProblemError } from "../lib/wireErrors";
import type { LibraryCardKind } from "../../wire";
import {
  batchSearchIsOverTheBoundSentence,
  BULK_CLOSE,
  bulkSelectionIsOverTheBoundSentence,
  RUN_WAS_NOT_STARTED,
  selectionPanelName,
  SETUP_INCOMPLETE_REFUSED,
  SETUP_IS_BEING_CHECKED,
  tooManySelected,
} from "./copy";
import { ChoiceOverlay, type ChoiceNotice, type ChoiceRow } from "./ChoiceOverlay";
import { noticeTextOf, type NoticeText } from "./Notice";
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

/** States `text` over a selection of `count`, with nothing to choose. Settles once the panel closes. */
export async function stateOverSelection(
  count: number,
  tone: "problem" | "info",
  text: NoticeText,
): Promise<void> {
  const anchor = pressedSelectionButton();
  await presentOverlay<ChoiceRow>((finish) =>
    createElement(ChoiceOverlay, {
      name: selectionPanelName(count),
      rows: [],
      notice: { kind: "box", tone, text },
      closeLabel: BULK_CLOSE,
      onChoose: finish,
      anchor,
    }),
  );
}

/** What a selection's panel offers. */
interface SelectionOffer<TRow extends ChoiceRow> {
  /**
   * The rows over the selection.
   *
   * @param maxSearched how many scenes one search may hold, or null until the setup has answered
   */
  readonly rows: (maxSearched: number | null) => readonly TRow[];
  readonly count: number;
  readonly kind: LibraryCardKind;
}

function problem(text: NoticeText): ChoiceNotice {
  return { kind: "box", tone: "problem", text };
}

function offered<TRow extends ChoiceRow>(
  { rows, count, kind }: SelectionOffer<TRow>,
  setup: SelectionReadiness | null,
): { rows: readonly TRow[]; notice: ChoiceNotice | null } {
  if (setup === null) {
    return {
      rows: rows(null).map((row) => ({ ...row, reason: SETUP_IS_BEING_CHECKED })),
      notice: { kind: "line", mark: "busy", sentence: SETUP_IS_BEING_CHECKED },
    };
  }
  if (setup.reason !== null) return { rows: [], notice: problem(noticeTextOf(setup.reason)) };
  if (setup.limits !== null && count > setup.limits.maxSelected) {
    return { rows: [], notice: problem(tooManySelected(kind, setup.limits.maxSelected)) };
  }
  return { rows: rows(setup.limits?.maxSearched ?? null), notice: null };
}

// The panel opens at once and states that the setup is being read. It stays mounted when the
// answer arrives, so a refusal lands in the live region the reader already has.
function ChoiceOnceSetUp<TRow extends ChoiceRow>({
  offer,
  anchor,
  onChoose,
}: Readonly<{
  offer: SelectionOffer<TRow>;
  anchor: DOMRect | undefined;
  onChoose: (row: TRow | null) => void;
}>) {
  const [setup, setSetup] = useState<SelectionReadiness | null>(null);

  useEffect(() => {
    let mounted = true;
    void readSetupReadiness().then((answer) => {
      if (mounted) setSetup(answer);
    });
    return () => {
      mounted = false;
    };
  }, []);

  return createElement(ChoiceOverlay<TRow>, {
    name: selectionPanelName(offer.count),
    ...offered(offer, setup),
    closeLabel: BULK_CLOSE,
    onChoose,
    anchor,
  });
}

/**
 * Offers the rows over a selection, which can be pressed once every setup check passes. Where one
 * fails, or the selection is larger than any row may act on, states why with nothing to choose.
 *
 * @returns the chosen row, or null when the reader leaves without choosing
 */
export function chooseOnceSetUp<TRow extends ChoiceRow>(
  offer: SelectionOffer<TRow>,
): Promise<TRow | null> {
  const anchor = pressedSelectionButton();
  return presentOverlay<TRow>((finish) =>
    createElement(ChoiceOnceSetUp<TRow>, { offer, anchor, onChoose: finish }),
  );
}

/**
 * Asks the reader to confirm the row they chose. A second overlay after the
 * chooser has resolved, rather than a dialog inside it: a selection-bar handler owns no React tree.
 *
 * @returns true when the reader confirms
 */
export async function confirmChoice(question: {
  /** The row's own label, on the confirm button. */
  readonly label: string;
  readonly title: string;
  readonly message: string;
  /** True where Cove cannot undo what the row does. */
  readonly destructive: boolean;
}): Promise<boolean> {
  const answer = await presentOverlay<true>((finish) =>
    createElement(PortaledConfirm, {
      ...question,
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
