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
  NO_WHISPARR_CONNECTED,
  SHOW_WHISPARR_STATUS,
  THE_STATUS_READ_DID_NOT_COMPLETE,
  WHISPARR_STATUS_COULD_NOT_BE_READ,
} from "../common/ui/copy";
import { WhisparrLogo } from "../common/ui/WhisparrLogo";
import {
  cardStatusRefusal,
  registeredCardCount,
  subscribeCardStatus,
  type LibraryPageRefusal,
} from "./cardStatusStore";
import { toggleLibraryStatus, useLibraryStatusOn } from "./libraryToggleStore";

// The sentence each refusal states beside the control's name, or null where the page was answered.
// Total by type, so a reason added to either vocabulary fails the build. Nothing connected is
// settled before anything leaves Cove, so a sentence about reaching Whisparr is false for it.
const REFUSAL_SENTENCES: Record<LibraryPageRefusal, string | null> = {
  none: null,
  noInstanceConnected: NO_WHISPARR_CONNECTED,
  instanceUnreachable: WHISPARR_STATUS_COULD_NOT_BE_READ,
  statusCouldNotBeRead: THE_STATUS_READ_DID_NOT_COMPLETE,
};

// A badge registers in its own effect and the coalescer folds the registrations one tick later, so
// a count read as the control turns on is the count of badges that had not mounted yet.
function useRegistrationsSettled(on: boolean): boolean {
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
  // The host mounts a card slot in its grid display mode only. No card registered while the host
  // reports cards on the page means a display mode with no card slot. No card registered on a page
  // with no cards, such as a filter that matched nothing, states no reason.
  //
  // With no visible label the accessible name is the only name there is, so the name leads and the
  // reason follows it.
  let pageReason = REFUSAL_SENTENCES[refusal];
  if (settled && registered === 0) {
    pageReason = !isLoading && totalCount > 0 ? NO_PLACE_FOR_A_CARD_STATUS_HERE : null;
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
      // Icon-only and bare, matching Cove's grid, list and wall buttons in the same toolbar group.
      // The shared `Button` primitive draws a different control from the ones beside it.
      className={`inline-flex items-center justify-center rounded-lg p-2 transition-colors ${
        on ? "text-accent" : "text-secondary hover:text-foreground"
      }`}
    >
      {/* Small enough to sit on one line with the host's own toolbar buttons. */}
      <WhisparrLogo className={on ? "h-4 w-4" : "h-4 w-4 opacity-60"} />
    </button>
  );
}
