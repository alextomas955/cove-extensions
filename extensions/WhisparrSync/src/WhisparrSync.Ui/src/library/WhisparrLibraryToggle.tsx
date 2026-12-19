/**
 * The control in a list toolbar that shows or hides the Whisparr status on every card of the page.
 *
 * One component serves all three list-page registrations. Of the host's list context it reads only
 * the page's total and loading flag, which the host passes as top-level props. It is never disabled:
 * an unreachable instance changes what it says, not whether it works, and pressing it again
 * re-issues the batch.
 */
import { useEffect, useState, useSyncExternalStore } from "react";

import {
  HIDE_WHISPARR_STATUS,
  NO_PLACE_FOR_A_CARD_STATUS_HERE,
  SHOW_WHISPARR_STATUS,
} from "../common/ui/copy";
import { WhisparrLogo } from "../common/ui/WhisparrLogo";
import { cardStatusRefusal, registeredCardCount, subscribeCardStatus } from "./cardStatusStore";
import { cardsHaveNoSlot, PAGE_REFUSAL_SENTENCES } from "./libraryTallyLogic";
import { toggleLibraryStatus, useLibraryStatusOn } from "./libraryToggleStore";

// A badge registers in its own effect and the coalescer folds the registrations one tick later, so
// a count read as the control turns on is the count of badges that had not mounted yet.
export function useRegistrationsSettled(on: boolean): boolean {
  const [settled, setSettled] = useState(false);

  useEffect(() => {
    const settle = setTimeout(() => {
      setSettled(on);
    });
    return () => {
      clearTimeout(settle);
    };
  }, [on]);

  return settled;
}

export function WhisparrLibraryToggle({
  totalCount,
  isLoading,
}: Readonly<{ totalCount: number; isLoading: boolean }>) {
  const on = useLibraryStatusOn();
  const refusal = useSyncExternalStore(subscribeCardStatus, cardStatusRefusal);
  const registered = useSyncExternalStore(subscribeCardStatus, registeredCardCount);
  const settled = useRegistrationsSettled(on);

  const name = on ? HIDE_WHISPARR_STATUS : SHOW_WHISPARR_STATUS;

  // A control that is off makes no claim about any card, so it states no reason. A reason left on
  // it would survive a page turn, because nothing registers to clear it.
  //
  // The control cannot ask whether the instance is reachable: the connection test is at a tier its
  // reader does not hold. The fact arrives only as a refusal from the batch it triggered.
  //
  // The host mounts a card slot in its grid display mode only. No card registered on a page with no
  // cards, such as a filter that matched nothing, states no reason.
  //
  // With no visible label the accessible name is the only name there is, so the name leads and the
  // reason follows it.
  let pageReason = PAGE_REFUSAL_SENTENCES[refusal];
  if (settled && registered === 0) {
    pageReason = cardsHaveNoSlot({ registered, totalCount, isLoading })
      ? NO_PLACE_FOR_A_CARD_STATUS_HERE
      : null;
  }
  const reason = on ? pageReason : null;
  const spoken = reason === null ? name : `${name}. ${reason}`;

  return (
    <button
      type="button"
      onClick={() => {
        toggleLibraryStatus();
      }}
      aria-pressed={on}
      title={spoken}
      aria-label={spoken}
      // Drawn as Cove's "Play random" control in the same toolbar group of the Videos page.
      // The border colour is held out of the shared classes, because a later host rule named
      // `border-border` resets the border colour of any element that carries it.
      className={`inline-flex min-h-10 items-center justify-center gap-1 rounded-lg border bg-card/70 px-2.5 py-2 text-sm transition-colors sm:min-h-0 sm:py-1 sm:text-xs ${
        on
          ? "border-accent/50 text-accent"
          : "border-border text-secondary hover:border-accent/50 hover:text-accent"
      }`}
    >
      <WhisparrLogo className="h-3.5 w-3.5" />
    </button>
  );
}
