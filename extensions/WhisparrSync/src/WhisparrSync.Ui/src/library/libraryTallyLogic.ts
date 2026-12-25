/**
 * How many cards on the page are in each state.
 *
 * The count is over the cards the reader is looking at, not over the library. A library here
 * reaches millions of entities, so a library-wide figure is a walk of all of it on every press.
 *
 * The four states partition the cards that were answered for, so they sum to `counted`. `inLibrary`
 * cross-cuts them: a monitored and an unmonitored card can each hold a file.
 */
import {
  COULD_NOT_REACH_WHISPARR,
  KEY_REFUSED_ELSEWHERE,
  NO_INSTANCE_CONNECTED,
  NO_PLACE_FOR_A_CARD_STATUS_HERE,
  NO_PLACE_FOR_A_GROUP_ITEM_STATUS_HERE,
  STATUS_COULD_NOT_BE_READ,
  STATUS_NEEDS_VIDEOS_VIEW,
  WHISPARR_REFUSED_THE_READ,
} from "../common/ui/copy";
import type { LibraryCardReading, WhisparrEntityState } from "../wire";
import type { LibraryPageRefusal } from "./cardStatusStore";

/**
 * What the library surfaces read of the list context the host spreads as top-level props. A list
 * inside a detail page passes its key and no loading flag, because the host draws its toolbar only
 * once the list has loaded. A list page passes the flag and no key.
 */
export interface ListContext {
  readonly totalCount: number;
  readonly isLoading?: boolean;
  readonly listKey?: string;
  readonly filter?: { readonly perPage?: number };
}

export interface LibraryTally {
  /** One entry per state, including the unknown one. */
  readonly states: Readonly<Record<WhisparrEntityState, number>>;
  /** How many of the counted cards the instance holds a file for. */
  readonly inLibrary: number;
  /** How many cards were answered for. The four primary states sum to this. */
  readonly counted: number;
}

const NONE: Record<WhisparrEntityState, number> = {
  monitored: 0,
  unmonitored: 0,
  notAdded: 0,
  excluded: 0,
  statusUnknown: 0,
};

/**
 * The tally over `readings`.
 *
 * A null reading is a card this extension cannot speak for. It is absent from every state and from
 * `counted`, so no figure on the row claims anything about it.
 */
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

/**
 * The sentence each page refusal states, or null where the page was answered. Total by type, so a
 * reason added to either vocabulary fails the build. Nothing connected is settled before anything
 * leaves Cove, so a sentence about reaching Whisparr is false for it.
 */
export const PAGE_REFUSAL_SENTENCES: Readonly<Record<LibraryPageRefusal, string | null>> = {
  none: null,
  noInstanceConnected: NO_INSTANCE_CONNECTED,
  instanceUnreachable: COULD_NOT_REACH_WHISPARR,
  keyRejected: KEY_REFUSED_ELSEWHERE,
  instanceRefused: WHISPARR_REFUSED_THE_READ,
  statusCouldNotBeRead: STATUS_COULD_NOT_BE_READ,
  statusNotPermitted: STATUS_NEEDS_VIDEOS_VIEW,
};

/**
 * Whether reading the page again can answer differently. Nothing connected and a refused key stay
 * so until the reader saves the settings, and a refused permission until an administrator grants
 * it.
 */
export const PAGE_REFUSAL_READS_AGAIN: Readonly<Record<LibraryPageRefusal, boolean>> = {
  none: false,
  noInstanceConnected: false,
  instanceUnreachable: true,
  keyRejected: false,
  instanceRefused: true,
  statusCouldNotBeRead: true,
  statusNotPermitted: false,
};

/**
 * Where the status shows, while the host reports cards on the page and none of them mounted a badge.
 * That is a display mode with no card slot, or a group with no video among its items. Null on any
 * other page, and on a page with no cards, such as a filter that matched nothing.
 */
export function noCardSlotSentence(
  page: ListContext & { readonly registered: number },
): string | null {
  if (page.registered > 0 || page.isLoading === true || page.totalCount === 0) return null;
  return page.listKey === "groupitems"
    ? NO_PLACE_FOR_A_GROUP_ITEM_STATUS_HERE
    : NO_PLACE_FOR_A_CARD_STATUS_HERE;
}

// Cove draws every card of a page up to this many, and above it only the cards near the reader.
const CARDS_DRAWN_WHOLE = 100;

/**
 * Whether Cove draws only some of the page's cards, so the count covers fewer than the page. A page
 * size of zero is Cove's endless page.
 */
export function drawsOnlyNearbyCards(perPage: number | undefined, totalCount: number): boolean {
  return (
    perPage === 0 ||
    (perPage !== undefined && perPage > CARDS_DRAWN_WHOLE && totalCount > CARDS_DRAWN_WHOLE)
  );
}
