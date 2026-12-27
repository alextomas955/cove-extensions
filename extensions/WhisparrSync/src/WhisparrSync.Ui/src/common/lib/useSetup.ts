import { useCallback, useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";

import {
  whisparrSyncGetAccessQueryKey,
  whisparrSyncGetSetupCheckOptions,
  whisparrSyncGetSetupCheckQueryKey,
  whisparrSyncReadSetupAgainMutation,
  type SetupCheckView,
} from "../../wire";
import { OWN_FEEDBACK } from "./ownFeedback";
import { setupStateOf } from "./setupLogic";
import { useReconnectPoll } from "./useReconnectPoll";
import { isPermissionRefusal, isSetupRefusal, retryUnlessRefused } from "./wireErrors";

/**
 * The setup, as the query that reads it and as what it says of a control that changes Whisparr.
 *
 * Read again while the connection check finds Whisparr unreachable or the read itself failed, so
 * the reason clears once Whisparr is back. A rejected key or a missing address changes only when
 * the reader saves the settings, and a permission refusal only when the account changes, so none
 * of them is read again.
 *
 * A failure stands until an answer replaces it, also while the setup is asked again. Otherwise a
 * control would change its reason at every ask, and the settings page would lose its Check again.
 */
export function useSetup() {
  const reconnectPoll = useReconnectPoll<SetupCheckView>(({ data, error }) => {
    const state = setupStateOf(data, error);
    return state.kind === "unread" || (state.kind === "failed" && state.reason === "unreachable");
  });
  const query = useQuery({
    ...whisparrSyncGetSetupCheckOptions(),
    retry: retryUnlessRefused,
    refetchInterval: reconnectPoll,
  });
  // A failed query that holds no data drops its error and goes back to pending while it asks again.
  const [lastError, setLastError] = useState<unknown>(null);
  if (query.error !== null && query.error !== lastError) setLastError(query.error);
  const asksAgain = query.isPending && query.errorUpdateCount > 0;
  return { state: setupStateOf(query.data, asksAgain ? lastError : query.error), query };
}

/**
 * A press's error handler that reads again what the refusal names, so the control then states the
 * check that failed or the permission the account lacks rather than a failure to try again.
 *
 * @returns the handler, whose promise settles once that was read
 */
export function useRereadSetupOnRefusal(): (error: unknown) => Promise<void> {
  const queryClient = useQueryClient();
  return useCallback(
    async (error: unknown) => {
      if (isSetupRefusal(error)) {
        await queryClient.invalidateQueries({ queryKey: whisparrSyncGetSetupCheckQueryKey() });
      } else if (isPermissionRefusal(error)) {
        await queryClient.invalidateQueries({ queryKey: whisparrSyncGetAccessQueryKey() });
      }
    },
    [queryClient],
  );
}

export interface SetupReadAgain {
  /** The setup is being read again, and the read that follows has not started yet. */
  readonly pending: boolean;
  /** Reads the setup again, then calls `then`, whether or not that answered. */
  readonly readAgain: (then: () => void) => void;
}

/**
 * Reads the setup again before a control asks Whisparr again.
 *
 * The server holds a setup reading that found Whisparr unreachable for some seconds, and answers
 * every read from it without sending anything to Whisparr. Whisparr coming back does not replace
 * it, so a read asked again first would answer the same. The server replaces only that kind of
 * reading, so a reading that passed is answered from the hold.
 */
export function useSetupReadAgain(): SetupReadAgain {
  const queryClient = useQueryClient();
  const again = useMutation({
    ...whisparrSyncReadSetupAgainMutation(),
    // The read that follows states the failure.
    meta: OWN_FEEDBACK,
    onSuccess: (view) => {
      queryClient.setQueryData(whisparrSyncGetSetupCheckQueryKey(), view);
    },
  });
  const { mutateAsync } = again;
  const readAgain = useCallback(
    (then: () => void) => {
      // Not a callback of `mutate`, which is dropped when the control goes before the answer.
      void mutateAsync({}).then(then, then);
    },
    [mutateAsync],
  );
  return { pending: again.isPending, readAgain };
}
