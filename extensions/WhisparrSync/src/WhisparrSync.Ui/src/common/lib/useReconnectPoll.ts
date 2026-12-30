/**
 * Asks a read again while its answer says Whisparr could not be reached or is too old, so an open
 * page recovers by itself.
 */
import { useRef } from "react";
import type { QueryState } from "@tanstack/react-query";

const FIRST_DELAY_MS = 5_000;
const LONGEST_DELAY_MS = 60_000;

// After these the page stays as it is until the user asks again.
const ASKS_BEFORE_GIVING_UP = 12;

/** False once the asks give up. */
function reconnectDelayMs(unreachedAnswers: number): number | false {
  if (unreachedAnswers > ASKS_BEFORE_GIVING_UP) return false;
  return Math.min(FIRST_DELAY_MS * 2 ** (unreachedAnswers - 1), LONGEST_DELAY_MS);
}

/**
 * The count is of answers, told apart by when each landed. TanStack Query calls the interval on
 * every render as well, so a count of calls would climb with renders. It also puts a failed query
 * that holds no data back to pending while it asks again, which is not an answer.
 */
export function useReconnectPoll<TData>(
  unreached: (state: QueryState<TData, unknown>) => boolean,
): (query: { state: QueryState<TData, unknown> }) => number | false {
  const streak = useRef({ answeredAt: -1, count: 0 });

  return ({ state }) => {
    if (state.status === "pending" && state.errorUpdateCount > 0) return false;

    if (!unreached(state)) {
      streak.current = { answeredAt: -1, count: 0 };
      return false;
    }

    const answeredAt = Math.max(state.dataUpdatedAt, state.errorUpdatedAt);
    if (answeredAt !== streak.current.answeredAt) {
      streak.current = { answeredAt, count: streak.current.count + 1 };
    }
    return reconnectDelayMs(streak.current.count);
  };
}
