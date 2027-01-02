/**
 * Announced when something this browser did changed what Whisparr has for a kind of card.
 *
 * Not the query cache: the badges read a POST route, which has no query key, and the selection-bar
 * handlers that announce a run execute outside React with no QueryClient to reach.
 */
import type { LibraryCardKind } from "../../wire";
import type { FollowedJob } from "./run";
import { whenRunEnds } from "./runCompletion";

/** "all" where nobody can name the cards. */
type ChangedCards = readonly number[] | "all";
type Listener = (kind: LibraryCardKind, coveIds: ChangedCards) => void;
type RunningListener = (
  kind: LibraryCardKind,
  coveIds: readonly number[],
  running: boolean,
) => void;

const listeners = new Set<Listener>();
const runningListeners = new Set<RunningListener>();

export function onCardsChanged(listener: Listener): () => void {
  listeners.add(listener);
  return () => {
    listeners.delete(listener);
  };
}

export function announceCardsChanged(kind: LibraryCardKind, coveIds: ChangedCards): void {
  for (const listener of listeners) listener(kind, coveIds);
}

export function onCardsRunning(listener: RunningListener): () => void {
  runningListeners.add(listener);
  return () => {
    runningListeners.delete(listener);
  };
}

function announceCardsRunning(
  kind: LibraryCardKind,
  coveIds: readonly number[],
  running: boolean,
): void {
  for (const listener of runningListeners) listener(kind, coveIds, running);
}

/**
 * Says these cards are being worked through, waits for the run, then says what changed.
 *
 * @returns what `whenRunEnds` answers for the run
 */
export async function announceWhenRunEnds(
  kind: LibraryCardKind,
  coveIds: readonly number[],
  jobId: string,
  onGoing?: (job: FollowedJob) => void,
): Promise<FollowedJob | null> {
  announceCardsRunning(kind, coveIds, true);
  const last = await whenRunEnds(jobId, onGoing);
  // Cleared whatever the wait came to, or a card would say it for as long as the page stayed open.
  announceCardsRunning(kind, coveIds, false);

  announceCardsChanged(kind, coveIds);
  return last;
}
