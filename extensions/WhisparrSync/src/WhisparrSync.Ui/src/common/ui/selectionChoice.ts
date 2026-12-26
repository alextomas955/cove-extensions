/**
 * The choice a selection bar's handler opens over the selected entities, and the sentence it states
 * there when the route refuses to start the run.
 */
import { createElement, useEffect, useState } from "react";
import { presentOverlay } from "@cove-extensions/ui-shared";

import { setupStateOf, type SetupState } from "../lib/setupLogic";
import { isSetupRefusal } from "../lib/wireErrors";
import { whisparrSyncGetAccess, whisparrSyncGetSetupCheck, type LibraryCardKind } from "../../wire";
import {
  BULK_CLOSE,
  RUN_WAS_NOT_STARTED,
  selectionPanelName,
  SETUP_INCOMPLETE_REFUSED,
  tooManySelected,
} from "./copy";
import { ChoiceOverlay, type ChoiceNotice, type ChoiceRow } from "./ChoiceOverlay";
import { noticeTextOf, type NoticeText } from "./Notice";
import { PortaledConfirm } from "./PortaledConfirm";

// Cove's list page wraps its selection bar in this class. The handler is called with no event, so
// the button that still holds focus is the only trace of which control opened the panel.
const SELECTION_BAR = ".list-page-selection-anchor";

/** The selection-bar button that was pressed, or undefined to centre the panel. */
function pressedSelectionButton(): HTMLElement | undefined {
  const active = document.activeElement;
  if (!(active instanceof HTMLButtonElement) || active.closest(SELECTION_BAR) === null) {
    return undefined;
  }
  return active;
}

/**
 * Whether Cove shows the account its settings pages, so a sentence over the selection can link to
 * one. Read once for each press and passed to every panel of that press. An answer that did not
 * arrive gives no link.
 */
export async function readCoveLinks(): Promise<boolean> {
  try {
    return (await whisparrSyncGetAccess({ throwOnError: true })).data.canOpenSettings;
  } catch {
    return false;
  }
}

/** States `text` over a selection of `count`, with nothing to choose. Settles once the panel closes. */
export async function stateOverSelection(
  count: number,
  tone: "problem" | "info",
  text: NoticeText,
  coveLinks: Promise<boolean>,
): Promise<void> {
  const anchor = pressedSelectionButton();
  const links = await coveLinks;
  await presentOverlay<ChoiceRow>((finish) =>
    createElement(ChoiceOverlay, {
      name: selectionPanelName(count),
      rows: [],
      notice: { kind: "box", tone, text },
      coveLinks: links,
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
  readonly coveLinks: Promise<boolean>;
}

/** Read once per press, because a selection handler owns no React tree to hold a query in. */
async function readSetup(): Promise<SetupState> {
  try {
    const { data } = await whisparrSyncGetSetupCheck({ throwOnError: true });
    return setupStateOf(data, null);
  } catch (error) {
    return setupStateOf(undefined, error);
  }
}

function problem(text: NoticeText): ChoiceNotice {
  return { kind: "box", tone: "problem", text };
}

function offered<TRow extends ChoiceRow>(
  { rows, count, kind }: Omit<SelectionOffer<TRow>, "coveLinks">,
  setup: SetupState,
): { rows: readonly TRow[]; notice: ChoiceNotice | null } {
  switch (setup.kind) {
    case "checking":
      return {
        rows: rows(null).map((row) => ({ ...row, reason: setup.sentence })),
        notice: { kind: "line", mark: "busy", sentence: setup.sentence },
      };
    case "ready": {
      const { maxSelected, maxSearched } = setup.limits;
      return count > maxSelected
        ? { rows: [], notice: problem(tooManySelected(kind, maxSelected)) }
        : { rows: rows(maxSearched), notice: null };
    }
    default:
      return { rows: [], notice: problem(noticeTextOf(setup.sentence)) };
  }
}

// The panel opens at once and states that the setup is being read. It stays mounted when the
// answer arrives, so a refusal lands in the live region the reader already has.
function ChoiceOnceSetUp<TRow extends ChoiceRow>({
  offer: { coveLinks, ...offer },
  anchor,
  onChoose,
}: Readonly<{
  offer: SelectionOffer<TRow>;
  anchor: HTMLElement | undefined;
  onChoose: (row: TRow | null) => void;
}>) {
  const [read, setRead] = useState(() => ({ setup: setupStateOf(undefined, null), links: false }));

  useEffect(() => {
    let mounted = true;
    // Both before either is drawn, so a refusal is announced once.
    void Promise.all([readSetup(), coveLinks]).then(([setup, links]) => {
      if (mounted) setRead({ setup, links });
    });
    return () => {
      mounted = false;
    };
  }, [coveLinks]);

  return createElement(ChoiceOverlay<TRow>, {
    name: selectionPanelName(offer.count),
    ...offered(offer, read.setup),
    coveLinks: read.links,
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
 * trace. A setup refusal names which check failed only in its text, so its sentence names none. A
 * selection over a limit is never sent, because the panel offers no row that would send it.
 */
export function selectionRefusalSentence(refusal: unknown): string {
  return isSetupRefusal(refusal) ? SETUP_INCOMPLETE_REFUSED : RUN_WAS_NOT_STARTED;
}
