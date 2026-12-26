/** The sentences of the status on Cove's cards and list pages. */
import type { LibraryCardKind, MetadataSource } from "../wire";
// Node, which runs the e2e specs, resolves only an explicit extension.
import { nounOfCard, underRemoteIds, SOURCE_NAME } from "../common/ui/copy.ts";

/** The library toolbar control's own name while the card badges are hidden. */
export const SHOW_WHISPARR_STATUS = "Show Whisparr status";

/** The same control's name once the badges are on. */
export const HIDE_WHISPARR_STATUS = "Hide Whisparr status";

/** What the row's counts are over, stated before them. */
export const ON_THIS_PAGE = "On this page";

/** The same, on a page so long that Cove draws only the cards near the reader. */
export const ON_SCREEN = "On screen";

/** The row while its cards are still being read, with or without the counts so far beside it. */
export const CHECKING_WHISPARR = "Checking Whisparr";

/** The badges are on where the display mode draws none, said on the control that turned them on. */
export const NO_PLACE_FOR_A_CARD_STATUS_HERE = "Select Grid to see Whisparr status on the cards.";

/** The same on a group's items, which can all be images or galleries with Grid already selected. */
export const NO_PLACE_FOR_A_GROUP_ITEM_STATUS_HERE =
  "Whisparr status shows only on video cards in Grid.";

/** The library page's status request failed, said where the count row reads it again. */
export const STATUS_COULD_NOT_BE_READ = "Cove could not read the Whisparr status.";

/**
 * What to check for the cards Whisparr was never asked about. A page read does not say whether a
 * card's ID is missing or there are several, so the sentence holds for both.
 *
 * @param kind which kind of card the page holds
 * @param source the source the page was read in, or null where the answer named none
 */
export function noUsableIdHelp(kind: LibraryCardKind, source: MetadataSource | null): string {
  const noun = nounOfCard(kind);
  const check = `Check the IDs ${underRemoteIds(noun)}.`;
  return source === null
    ? check
    : `Whisparr finds ${noun}s only by ${SOURCE_NAME[source]} ID. ${check}`;
}

/**
 * Why one card was never asked about, for its chip's title.
 *
 * @param kind which kind of card the page holds
 * @param source the source the page was read in, or null where the answer named none
 */
export function notLinkedReason(kind: LibraryCardKind, source: MetadataSource | null): string {
  const noun = nounOfCard(kind);
  const lacks =
    source === null
      ? `Cove has no usable ID for this ${noun} from the metadata source Whisparr uses.`
      : `Cove has no usable ${SOURCE_NAME[source]} ID for this ${noun}.`;
  return `${lacks} ${noUsableIdHelp(kind, source)}`;
}
