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
// the button that still holds focus is the only trace of which one was pressed.
const SELECTION_BAR = ".list-page-selection-anchor";

/** Undefined centres the panel. */
function pressedSelectionButton(): HTMLElement | undefined {
  const active = document.activeElement;
  if (!(active instanceof HTMLButtonElement) || active.closest(SELECTION_BAR) === null) {
    return undefined;
  }
  return active;
}

/** Settles once the panel closes. */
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

interface SelectionOffer<TRow extends ChoiceRow> {
  /**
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

// The panel stays mounted when the setup answers, so a refusal lands in a live region that a screen
// reader already knows.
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
 * States why with nothing to choose where a setup check fails, or where the selection is larger
 * than any row may act on.
 *
 * @returns null when the user leaves without choosing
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
 * A second overlay after the chooser has resolved, because a selection-bar handler owns no React
 * tree.
 */
export async function confirmOverSelection(question: {
  readonly label: string;
  readonly title: string;
  readonly message: string;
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
