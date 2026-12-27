import type { LibraryCardKind, MetadataSource } from "../wire";
// The e2e specs load this module under Node, which resolves only an explicit extension.
import { nounOfCard, underRemoteIds, SOURCE_NAME } from "../common/ui/copy.ts";

export const SHOW_WHISPARR_STATUS = "Show Whisparr status";

export const HIDE_WHISPARR_STATUS = "Hide Whisparr status";

export const ON_THIS_PAGE = "On this page";

/** For a page so long that Cove draws only the cards near the user. */
export const ON_SCREEN = "On screen";

export const CHECKING_WHISPARR = "Checking Whisparr";

/** For a display mode that draws no badge. */
export const NO_PLACE_FOR_A_CARD_STATUS_HERE = "Select Grid to see Whisparr status on the cards.";

/** A group's items can all be images or galleries, with Grid already selected. */
export const NO_PLACE_FOR_A_GROUP_ITEM_STATUS_HERE =
  "Whisparr status shows only on video cards in Grid.";

export const STATUS_COULD_NOT_BE_READ = "Cove could not read the Whisparr status.";

/**
 * Holds both for a missing ID and for several, because a page read does not say which.
 *
 * @param source null where the answer named none
 */
export function noUsableIdHelp(kind: LibraryCardKind, source: MetadataSource | null): string {
  const noun = nounOfCard(kind);
  const check = `Check the IDs ${underRemoteIds(noun)}.`;
  return source === null
    ? check
    : `Whisparr finds ${noun}s only by ${SOURCE_NAME[source]} ID. ${check}`;
}

/** @param source null where the answer named none */
export function notLinkedReason(kind: LibraryCardKind, source: MetadataSource | null): string {
  const noun = nounOfCard(kind);
  const lacks =
    source === null
      ? `Cove has no usable ID for this ${noun} from the metadata source Whisparr uses.`
      : `Cove has no usable ${SOURCE_NAME[source]} ID for this ${noun}.`;
  return `${lacks} ${noUsableIdHelp(kind, source)}`;
}
