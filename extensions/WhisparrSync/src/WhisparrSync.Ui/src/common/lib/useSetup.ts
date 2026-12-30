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
import { setupStateOf } from "./setupState";
import { useReconnectPoll } from "./useReconnectPoll";
import { isPermissionRefusal, isSetupRefusal, retryUnlessRefused } from "./wireErrors";

/**
 * Read again while the connection check finds Whisparr unreachable or too old, or the read itself
 * failed. An update of Whisparr saves no setting. The other faults change only when the user saves the settings or the account changes.
 *
 * A failure stands until an answer replaces it, also while the setup is asked again. Otherwise a
 * control would change its reason at every ask.
 */
export function useSetup() {
  const reconnectPoll = useReconnectPoll<SetupCheckView>(({ data, error }) => {
    const state = setupStateOf(data, error);
    return (
      state.kind === "unread" ||
      (state.kind === "failed" &&
        (state.reason === "unreachable" || state.reason === "versionTooOld"))
    );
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
 * found Whisparr unreachable or too old for some seconds, and answers every read from it without asking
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
