/**
 * Counted over the cards on screen and not over the library, which can hold millions. The states
 * sum to `counted`. `inLibrary` cross-cuts them.
 */
import type { LibraryCardKind, LibraryCardReading, WhisparrEntityState } from "../wire";
import { noCardSlotSentence, type ListContext } from "./pageReasonLogic";
import { ON_SCREEN, ON_THIS_PAGE } from "./libraryCopy";

export interface LibraryTally {
  readonly states: Readonly<Record<WhisparrEntityState, number>>;
  readonly inLibrary: number;
  /** Includes a reading of unknown status. */
  readonly counted: number;
}

const NONE: Record<WhisparrEntityState, number> = {
  monitored: 0,
  unmonitored: 0,
  notAdded: 0,
  excluded: 0,
  statusUnknown: 0,
};

/** A null reading is a card Whisparr was not asked about, so no figure counts it. */
export function tallyReadings(readings: readonly (LibraryCardReading | null)[]): LibraryTally {
  const states = { ...NONE };
  let inLibrary = 0;
  let counted = 0;

  for (const reading of readings) {
    if (reading === null) continue;
    counted++;
    states[reading.state]++;
    if (reading.inLibrary === true) inLibrary++;
  }

  return { states, inLibrary, counted };
}

// Cove draws every card of a page up to this many, and above it only the cards near the user.
const CARDS_DRAWN_WHOLE = 100;

/** A page size of zero is Cove's endless page. */
function drawsOnlyNearbyCards(perPage: number | undefined, totalCount: number): boolean {
  return (
    perPage === 0 ||
    (perPage !== undefined && perPage > CARDS_DRAWN_WHOLE && totalCount > CARDS_DRAWN_WHOLE)
  );
}

/** `nothing` is a page with no cards. */
export type RowState =
  | { readonly kind: "nothing" | "checking" | "figures" }
  | { readonly kind: "noCardSlot" | "refused"; readonly sentence: string };

/**
 * @param page.settled whether the cards of the page have had the time to mount their badges
 * @param refusedWhole why no card on the page could be answered for, or null where one was
 */
export function rowStateFor(
  page: ListContext & {
    readonly registered: number;
    readonly answered: number;
    readonly settled: boolean;
  },
  refusedWhole: string | null,
): RowState {
  if (page.registered === 0) {
    const noSlot = page.settled ? noCardSlotSentence(page) : null;
    if (noSlot !== null) return { kind: "noCardSlot", sentence: noSlot };
    const cardsToCome = page.isLoading === true || (page.totalCount > 0 && !page.settled);
    return { kind: cardsToCome ? "checking" : "nothing" };
  }
  // The reason stands in place of the figures, because a row of zeroes would contradict it.
  if (refusedWhole !== null) return { kind: "refused", sentence: refusedWhole };
  return { kind: page.answered === 0 ? "checking" : "figures" };
}

// `excluded` is drawn on scene rows only, because Whisparr's exclusion list is read for scenes
// alone.
const FIGURE_ORDER: readonly WhisparrEntityState[] = [
  "monitored",
  "unmonitored",
  "notAdded",
  "excluded",
  "statusUnknown",
];

export interface PageFigures {
  /** Without the states no card is in. */
  readonly states: readonly { readonly state: WhisparrEntityState; readonly count: number }[];
  readonly notLinked: number;
  readonly files: number;
  /** The page, or only the cards on screen. */
  readonly scope: string;
  /** Some cards of the page have no answer yet, so the figures are a subtotal. */
  readonly counting: boolean;
}

/** @param statesAReason whether the row states why some cards have no answer */
export function pageFigures({
  kind,
  tally,
  page,
  statesAReason,
}: {
  readonly kind: LibraryCardKind;
  readonly tally: LibraryTally;
  readonly page: ListContext & { readonly registered: number; readonly answered: number };
  readonly statesAReason: boolean;
}): PageFigures {
  return {
    // Where the row states a reason, a card of unknown status is one it is about.
    states: FIGURE_ORDER.filter(
      (state) =>
        tally.states[state] > 0 &&
        (kind === "video" || state !== "excluded") &&
        (state !== "statusUnknown" || !statesAReason),
    ).map((state) => ({ state, count: tally.states[state] })),
    // Without it the figures cover fewer cards than the page holds. Where the row states a reason,
    // a card with no answer can be one whose read failed, so none is counted.
    notLinked: statesAReason ? 0 : page.answered - tally.counted,
    // Scene cards only, because no studio or performer answer says whether it has a file.
    files: kind === "video" ? tally.inLibrary : 0,
    scope: drawsOnlyNearbyCards(page.filter?.perPage, page.totalCount) ? ON_SCREEN : ON_THIS_PAGE,
    counting: page.answered < page.registered,
  };
}
