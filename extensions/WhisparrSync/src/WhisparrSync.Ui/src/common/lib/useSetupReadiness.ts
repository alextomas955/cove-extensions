import { useCallback } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";

import {
  type SetupCheckKind,
  whisparrSyncGetSetupCheck,
  whisparrSyncGetSetupCheckOptions,
  whisparrSyncGetSetupCheckQueryKey,
  whisparrSyncReadSetupAgainMutation,
  type SetupCheckView,
} from "../../wire";
import { OWN_FEEDBACK } from "./ownFeedback";
import { setupBlockReason } from "./setupLogic";
import { useReconnectPoll } from "./useReconnectPoll";
import { isPermissionRefusal, ProblemError, retryUnlessRefused } from "./wireErrors";

/**
 * Why a control that changes Whisparr is unavailable, or null once every setup check passed.
 *
 * Read again while the connection check finds Whisparr unreachable or the read itself failed, so
 * the reason clears once Whisparr is back. A rejected key or a missing address changes only when
 * the reader saves the settings, and a permission refusal only when the account changes, so none
 * of them is read again.
 *
 * @param sentence how the failed check is named, which differs where no settings path is needed
 */
export function useSetupReadiness(
  sentence?: (kind: SetupCheckKind | undefined) => string,
): string | null {
  const reconnectPoll = useReconnectPoll<SetupCheckView>(
    (state) =>
      (state.status === "error" && !isPermissionRefusal(state.error)) ||
      (state.data?.items.some(
        (item) =>
          item.kind === "connection" && item.state === "failed" && item.reason === "unreachable",
      ) ??
        false),
  );
  const query = useQuery({
    ...whisparrSyncGetSetupCheckOptions(),
    retry: retryUnlessRefused,
    refetchInterval: reconnectPoll,
  });
  return setupBlockReason(
    { view: query.data ?? null, failed: query.isError, refused: isPermissionRefusal(query.error) },
    sentence,
  );
}

/** Whether the server refused a press because a setup check failed after the control last read it. */
export function isSetupRefusal(error: unknown): boolean {
  return error instanceof ProblemError && error.code === "SETUP_INCOMPLETE";
}

/**
 * A press's error handler that reads the setup again after a setup refusal, so the control then
 * states the check that failed rather than a failure to try again.
 */
export function useRereadSetupOnRefusal(): (error: unknown) => void {
  const queryClient = useQueryClient();
  return useCallback(
    (error: unknown) => {
      if (isSetupRefusal(error)) {
        void queryClient.invalidateQueries({ queryKey: whisparrSyncGetSetupCheckQueryKey() });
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
  const { mutate } = again;
  const readAgain = useCallback(
    (then: () => void) => {
      mutate({}, { onSettled: then });
    },
    [mutate],
  );
  return { pending: again.isPending, readAgain };
}

/** The same reason for a selection handler, which owns no React tree to hold a query in. */
export async function readSetupReadiness(): Promise<string | null> {
  try {
    const { data } = await whisparrSyncGetSetupCheck({ throwOnError: true });
    return setupBlockReason({ view: data, failed: false, refused: false });
  } catch (error) {
    return setupBlockReason({ view: null, failed: true, refused: isPermissionRefusal(error) });
  }
}
