import {
  COULD_NOT_REACH_WHISPARR,
  KEY_REFUSED_ELSEWHERE,
  NO_INSTANCE_CONNECTED,
  STATUS_NEEDS_VIDEOS_VIEW,
  WHISPARR_REFUSED_THE_READ,
  WHISPARR_TOO_OLD,
} from "../common/ui/copy";
import type { LibraryStatusRefusalKind } from "../wire";
import {
  NO_PLACE_FOR_A_CARD_STATUS_HERE,
  NO_PLACE_FOR_A_GROUP_ITEM_STATUS_HERE,
  STATUS_COULD_NOT_BE_READ,
} from "./libraryCopy";

/**
 * Cove's list context. A list inside a detail page passes its list key and no loading flag, because
 * Cove draws its toolbar only once the list has loaded. A list page passes the flag and no key.
 */
export interface ListContext {
  readonly totalCount: number;
  readonly isLoading?: boolean;
  readonly listKey?: string;
  readonly filter?: { readonly perPage?: number };
}

/** The server's reasons, and the ones the browser establishes when a request produced no body. */
export type LibraryPageRefusal =
  LibraryStatusRefusalKind | "statusCouldNotBeRead" | "statusNotPermitted";

/**
 * With nothing connected Whisparr was never asked, so that sentence does not say it was not
 * reached.
 */
export const PAGE_REFUSAL_SENTENCES: Readonly<Record<LibraryPageRefusal, string | null>> = {
  none: null,
  noInstanceConnected: NO_INSTANCE_CONNECTED,
  instanceUnreachable: COULD_NOT_REACH_WHISPARR,
  keyRejected: KEY_REFUSED_ELSEWHERE,
  whisparrTooOld: WHISPARR_TOO_OLD,
  instanceRefused: WHISPARR_REFUSED_THE_READ,
  statusCouldNotBeRead: STATUS_COULD_NOT_BE_READ,
  statusNotPermitted: STATUS_NEEDS_VIDEOS_VIEW,
};

/**
 * Nothing connected and a refused key stay so until the user saves the settings, and a refused
 * permission until an administrator grants it.
 */
export const PAGE_REFUSAL_READS_AGAIN: Readonly<Record<LibraryPageRefusal, boolean>> = {
  none: false,
  noInstanceConnected: false,
  instanceUnreachable: true,
  keyRejected: false,
  whisparrTooOld: true,
  instanceRefused: true,
  statusCouldNotBeRead: true,
  statusNotPermitted: false,
};

/**
 * For a page on which no card mounted a badge: a display mode with no card slot, or a group with no
 * video among its items. Null while the list loads, and on a page with no cards.
 */
export function noCardSlotSentence(page: ListContext): string | null {
  if (page.isLoading === true || page.totalCount === 0) return null;
  return page.listKey === "groupitems"
    ? NO_PLACE_FOR_A_GROUP_ITEM_STATUS_HERE
    : NO_PLACE_FOR_A_CARD_STATUS_HERE;
}
