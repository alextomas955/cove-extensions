/**
 * The control in a list toolbar that shows or hides the Whisparr status on every card of the page.
 *
 * One component serves every list registration, and the page's key says which cards it speaks for. It
 * is never disabled: an unreachable instance changes what it says, not whether it works, and
 * pressing it again re-issues the batch.
 */
import { nameWithReason } from "../common/ui/copy";
import { WhisparrLogo } from "../common/ui/WhisparrLogo";
import type { LibraryCardKind } from "../wire";
import { toggleLibraryStatus, useLibraryStatusOn } from "./libraryToggleStore";
import { noCardSlotSentence, PAGE_REFUSAL_SENTENCES, type ListContext } from "./pageReasonLogic";
import { useLibraryTally } from "./useLibraryTally";
import { HIDE_WHISPARR_STATUS, SHOW_WHISPARR_STATUS } from "./libraryCopy";

// The list pages that register the control, by the page key Cove gives its slot.
const PAGE_KINDS = {
  videos: "video",
  studios: "studio",
  performers: "performer",
} as const satisfies Record<string, LibraryCardKind>;

type Props = Readonly<ListContext & { pageKey?: keyof typeof PAGE_KINDS }>;

export function WhisparrLibraryToggle({ pageKey, totalCount, isLoading, listKey }: Props) {
  const on = useLibraryStatusOn();
  // A list inside a detail page gives no page key, and the control is only on its scene lists.
  const kind = pageKey === undefined ? "video" : PAGE_KINDS[pageKey];
  const { refusal, registered, settled } = useLibraryTally(kind);

  const name = on ? HIDE_WHISPARR_STATUS : SHOW_WHISPARR_STATUS;

  // A control that is off makes no claim about any card, so it states no reason. A reason left on
  // it would survive a page turn, because nothing registers to clear it.
  //
  // The control cannot ask whether the instance is reachable: the connection test is at a tier its
  // reader does not hold. The fact arrives only as a refusal from the batch it triggered.
  //
  // A reason outlives the cards it was read for, so it is stated only while such a card is on screen.
  //
  // With no visible label the accessible name is the only name there is, so the name leads and the
  // reason follows it.
  let reason: string | null = null;
  if (on && registered > 0) {
    reason = PAGE_REFUSAL_SENTENCES[refusal];
  } else if (on && settled) {
    reason = noCardSlotSentence({ totalCount, isLoading, listKey });
  }
  const spoken = reason === null ? name : nameWithReason(name, reason);

  return (
    <button
      type="button"
      onClick={() => {
        toggleLibraryStatus();
      }}
      title={spoken}
      aria-label={spoken}
      // The size of Cove's own toolbar controls.
      // The border colour is held out of the shared classes, because a later host rule named
      // `border-border` resets the border colour of any element that carries it.
      className={`inline-flex min-h-11 min-w-11 items-center justify-center rounded-lg border bg-card/70 px-2 transition-colors sm:min-h-9 sm:min-w-9 ${
        on
          ? "border-accent/50 text-accent"
          : "border-border text-secondary hover:border-accent/50 hover:text-accent"
      }`}
    >
      <WhisparrLogo className="h-4 w-4" />
    </button>
  );
}
