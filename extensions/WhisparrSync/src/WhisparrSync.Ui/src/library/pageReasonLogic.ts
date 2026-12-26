/** Why a list page, or some of its cards, shows no Whisparr status. */
import {
  COULD_NOT_REACH_WHISPARR,
  KEY_REFUSED_ELSEWHERE,
  NO_INSTANCE_CONNECTED,
  STATUS_NEEDS_VIDEOS_VIEW,
  WHISPARR_REFUSED_THE_READ,
} from "../common/ui/copy";
import type { LibraryStatusRefusalKind } from "../wire";
import {
  NO_PLACE_FOR_A_CARD_STATUS_HERE,
  NO_PLACE_FOR_A_GROUP_ITEM_STATUS_HERE,
  STATUS_COULD_NOT_BE_READ,
} from "./libraryCopy";

/**
 * What the library surfaces read of the list context the host spreads as top-level props. A list
 * inside a detail page passes its list key and no loading flag, because the host draws its toolbar
 * only once the list has loaded. A list page passes the flag and no list key.
 */
export interface ListContext {
  readonly totalCount: number;
  readonly isLoading?: boolean;
  readonly listKey?: string;
  readonly filter?: { readonly perPage?: number };
}

/**
 * Why a page could not be answered for, including the reasons the browser establishes itself.
 *
 * `LibraryStatusRefusalKind` is the server's vocabulary. A request that produced no body carries a
 * reason of its own rather than one naming a conclusion nobody reached. Cove refusing the caller
 * for want of a permission is told apart, because reading again meets the same refusal.
 */
export type LibraryPageRefusal =
  LibraryStatusRefusalKind | "statusCouldNotBeRead" | "statusNotPermitted";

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
 * Where the status shows, for a page on which no card mounted a badge. While the host reports cards
 * there, that is a display mode with no card slot, or a group with no video among its items. Null
 * while the list loads, and on a page with no cards, such as a filter that matched nothing.
 */
export function noCardSlotSentence(page: ListContext): string | null {
  if (page.isLoading === true || page.totalCount === 0) return null;
  return page.listKey === "groupitems"
    ? NO_PLACE_FOR_A_GROUP_ITEM_STATUS_HERE
    : NO_PLACE_FOR_A_CARD_STATUS_HERE;
}
