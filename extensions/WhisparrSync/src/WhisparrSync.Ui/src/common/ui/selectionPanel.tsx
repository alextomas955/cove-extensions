/** The panels a selection bar's handler opens over the selected entities. */
import { useEffect, useState } from "react";
import { presentOverlay } from "@cove-extensions/ui-shared";

import { setupStateOf, type SetupState } from "../lib/setupLogic";
import type { LibraryCardKind } from "../../wire";
import { selectionPanelName, tooManySelected } from "./copy";
import { ChoiceOverlay, type ChoiceNotice, type ChoiceRow } from "./ChoiceOverlay";
import { noticeTextOf, type NoticeText } from "./Notice";
import { CoveLinksContext } from "./PlaceSentence";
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

/** States `text` over a selection of `count`, with nothing to choose. Settles once the panel closes. */
export async function stateOverSelection(
  count: number,
  tone: "problem" | "info",
  text: NoticeText,
  coveLinks: Promise<boolean>,
): Promise<void> {
  const anchor = pressedSelectionButton();
  const links = await coveLinks;
  await presentOverlay<ChoiceRow>((finish) => (
    <CoveLinksContext value={links}>
      <ChoiceOverlay
        name={selectionPanelName(count)}
        rows={[]}
        notice={{ kind: "box", tone, text }}
        onChoose={finish}
        anchor={anchor}
      />
    </CoveLinksContext>
  ));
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
  readonly setup: Promise<SetupState>;
  readonly coveLinks: Promise<boolean>;
}

function problem(text: NoticeText): ChoiceNotice {
  return { kind: "box", tone: "problem", text };
}

function offered<TRow extends ChoiceRow>(
  { rows, count, kind }: Pick<SelectionOffer<TRow>, "rows" | "count" | "kind">,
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
function SelectionChoice<TRow extends ChoiceRow>({
  offer,
  anchor,
  onChoose,
}: Readonly<{
  offer: SelectionOffer<TRow>;
  anchor: HTMLElement | undefined;
  onChoose: (row: TRow | null) => void;
}>) {
  const [read, setRead] = useState(() => ({ setup: setupStateOf(undefined, null), links: false }));

  const { setup, coveLinks } = offer;
  useEffect(() => {
    let mounted = true;
    // Both before either is drawn, so a refusal is announced once.
    void Promise.all([setup, coveLinks]).then(([state, links]) => {
      if (mounted) setRead({ setup: state, links });
    });
    return () => {
      mounted = false;
    };
  }, [setup, coveLinks]);

  return (
    <CoveLinksContext value={read.links}>
      <ChoiceOverlay
        name={selectionPanelName(offer.count)}
        {...offered(offer, read.setup)}
        onChoose={onChoose}
        anchor={anchor}
      />
    </CoveLinksContext>
  );
}

/**
 * Offers the rows over a selection, which can be pressed once every setup check passes. Where one
 * fails, or the selection is larger than any row may act on, states why with nothing to choose.
 *
 * @returns the chosen row, or null when the reader leaves without choosing
 */
export function chooseOverSelection<TRow extends ChoiceRow>(
  offer: SelectionOffer<TRow>,
): Promise<TRow | null> {
  const anchor = pressedSelectionButton();
  return presentOverlay<TRow>((finish) => (
    <SelectionChoice offer={offer} anchor={anchor} onChoose={finish} />
  ));
}

/**
 * Asks the reader to confirm the row they chose. A second overlay after the
 * chooser has resolved, rather than a dialog inside it: a selection-bar handler owns no React tree.
 *
 * @returns true when the reader confirms
 */
export async function confirmOverSelection(question: {
  /** The row's own label, on the confirm button. */
  readonly label: string;
  readonly title: string;
  readonly message: string;
  /** True where Cove cannot undo what the row does. */
  readonly destructive: boolean;
}): Promise<boolean> {
  const answer = await presentOverlay<true>((finish) => (
    <PortaledConfirm
      {...question}
      onConfirm={() => {
        finish(true);
      }}
      onCancel={() => {
        finish(null);
      }}
    />
  ));

  return answer === true;
}
