/**
 * Never disabled: with Whisparr unreachable it still works, and a second press sends the read
 * again.
 */
import { nameWithReason } from "../common/ui/copy";
import { WhisparrLogo } from "../common/ui/WhisparrLogo";
import type { LibraryCardKind } from "../wire";
import { toggleLibraryStatus, useLibraryStatusOn } from "./libraryToggleStore";
import { noCardSlotSentence, PAGE_REFUSAL_SENTENCES, type ListContext } from "./pageReasonLogic";
import { useLibraryTally } from "./useLibraryTally";
import { HIDE_WHISPARR_STATUS, SHOW_WHISPARR_STATUS } from "./libraryCopy";

/** By the page key Cove gives its slot. */
const PAGE_KINDS = {
  videos: "video",
  studios: "studio",
  performers: "performer",
} as const satisfies Record<string, LibraryCardKind>;

type Props = Readonly<ListContext & { pageKey?: keyof typeof PAGE_KINDS }>;

export function WhisparrLibraryToggle({
  pageKey,
  totalCount,
  isLoading,
  listKey,
}: Readonly<Props>) {
  const on = useLibraryStatusOn();
  // A list inside a detail page gives no page key, and the control is only on its scene lists.
  const kind = pageKey === undefined ? "video" : PAGE_KINDS[pageKey];
  const { refusal, registered, settled } = useLibraryTally(kind);

  const name = on ? HIDE_WHISPARR_STATUS : SHOW_WHISPARR_STATUS;

  // A control that is off states no reason, because nothing registers to clear one. A reason
  // outlives the cards it was read for, so it is stated only while such a card is on screen.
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
      onClick={() => toggleLibraryStatus()}
      title={spoken}
      aria-label={spoken}
      // The size of Cove's own toolbar controls. The border colour is not among the shared classes,
      // because a later rule in Cove's stylesheet for `border-border` resets it.
      className={`inline-flex min-h-11 min-w-11 items-center justify-center rounded-lg border bg-card/70 px-1 transition-colors sm:min-h-9 sm:min-w-9 ${
        on
          ? "border-accent/50"
          : "border-border text-secondary hover:border-accent/50 hover:text-accent"
      }`}
    >
      <WhisparrLogo look={on ? "colour" : "outline"} className="h-6 w-6" />
    </button>
  );
}
