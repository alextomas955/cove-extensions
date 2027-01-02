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
import { setupStateOf, type SetupState } from "./setupState";
import { useReconnectPoll } from "./useReconnectPoll";
import { isPermissionRefusal, isSetupRefusal, retryUnlessRefused } from "./wireErrors";

/**
 * Read again while the connection check finds Whisparr unreachable or the read itself failed. The
 * other faults change when the user saves the settings, updates Whisparr or the account changes.
 *
 * A failure stands until an answer replaces it, also while the setup is asked again. Otherwise a
 * control would change its reason at every ask.
 *
 * @param enabled false while the caller has nothing to state, so it sends no read
 * @param onReturn "always" where the user comes back to the page or its tab to see if a check passes
 * now. The server answers from its last reading while nothing changed.
 * @param askAgainMs how long to wait before the setup is read again in a state that is not read again
 * otherwise, or false. For a page without a control that checks it again.
 */
export function useSetup(
  enabled = true,
  onReturn: true | "always" = true,
  askAgainMs: (state: SetupState) => number | false = () => false,
) {
  const reconnectPoll = useReconnectPoll<SetupCheckView>(({ data, error }) => {
    const state = setupStateOf(data, error);
    return state.kind === "unread" || (state.kind === "failed" && state.reason === "unreachable");
  });
  const query = useQuery({
    ...whisparrSyncGetSetupCheckOptions(),
    retry: retryUnlessRefused,
    refetchInterval: (query) =>
      reconnectPoll(query) || askAgainMs(setupStateOf(query.state.data, query.state.error)),
    refetchOnMount: onReturn,
    refetchOnWindowFocus: onReturn,
    enabled,
  });
  // A failed query that holds no data drops its error and goes back to pending while it asks again.
  const [lastError, setLastError] = useState<unknown>(null);
  if (query.error !== null && query.error !== lastError) setLastError(query.error);
  const asksAgain = query.isPending && query.errorUpdateCount > 0;
  return { state: setupStateOf(query.data, asksAgain ? lastError : query.error), query };
}

/**
 * A press's error handler that reads again what the refusal names, so the control states the check
 * that failed or the permission the account lacks.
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
  readonly pending: boolean;
  /** Calls `then` whether or not the read answered. */
  readonly readAgain: (then: () => void) => void;
}

/**
 * Reads the setup again before a control asks Whisparr again. The server holds a setup reading that
 * found Whisparr unreachable for some seconds, and answers every read from it without asking
 * Whisparr. It replaces only that kind of reading here.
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
