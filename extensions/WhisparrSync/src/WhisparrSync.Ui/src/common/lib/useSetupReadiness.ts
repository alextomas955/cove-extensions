import { useCallback } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";

import {
  type SetupCheckKind,
  whisparrSyncGetAccessOptions,
  whisparrSyncGetAccessQueryKey,
  whisparrSyncGetSetupCheck,
  whisparrSyncGetSetupCheckOptions,
  whisparrSyncGetSetupCheckQueryKey,
  whisparrSyncReadSetupAgainMutation,
  type SetupCheckView,
} from "../../wire";
import { CHANGE_NEEDS_CONFIGURE_PERMISSION } from "../ui/copy";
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

/**
 * Why a control that changes Whisparr is unavailable: the account's missing permission, which no
 * setup change can lift, or else the setup's own reason.
 */
export function useChangeReadiness(): string | null {
  const setupReason = useSetupReadiness();
  return useCanChangeWhisparr() ? setupReason : CHANGE_NEEDS_CONFIGURE_PERMISSION;
}

/** False once Cove has answered that the account lacks the permission a change to Whisparr needs. */
export function useCanChangeWhisparr(): boolean {
  const access = useQuery({ ...whisparrSyncGetAccessOptions(), retry: retryUnlessRefused });
  return access.data?.canChangeWhisparr !== false;
}

/**
 * Whether Cove shows the account its settings pages. Cove sends any other account to its own
 * account page, so a sentence names a Cove settings place without a link for it.
 *
 * @param enabled false while the caller states no sentence, so it sends no read; the answer is
 *   then false
 */
export function useCanOpenSettings(enabled = true): boolean {
  const access = useQuery({
    ...whisparrSyncGetAccessOptions(),
    retry: retryUnlessRefused,
    enabled,
  });
  return access.data?.canOpenSettings === true;
}

/** Whether the server refused a press because a setup check failed after the control last read it. */
export function isSetupRefusal(error: unknown): boolean {
  return error instanceof ProblemError && error.code === "SETUP_INCOMPLETE";
}

/**
 * Whether a press was refused for a reason the control states once it reads again: a setup check
 * that failed, or a permission the account lost since the control last read it.
 */
export function isReadinessRefusal(error: unknown): boolean {
  return isSetupRefusal(error) || isPermissionRefusal(error);
}

/**
 * A press's error handler that reads again what the refusal names, so the control then states the
 * check that failed or the permission the account lacks rather than a failure to try again.
 */
export function useRereadSetupOnRefusal(): (error: unknown) => void {
  const queryClient = useQueryClient();
  return useCallback(
    (error: unknown) => {
      if (isSetupRefusal(error)) {
        void queryClient.invalidateQueries({ queryKey: whisparrSyncGetSetupCheckQueryKey() });
      } else if (isPermissionRefusal(error)) {
        void queryClient.invalidateQueries({ queryKey: whisparrSyncGetAccessQueryKey() });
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

/** The setup as a selection handler reads it: the same reason, and how much one press may cover. */
export interface SelectionReadiness {
  readonly reason: string | null;
  /** Null where the setup could not be read, which the reason then states. */
  readonly limits: Pick<SetupCheckView, "maxSelected" | "maxSearched"> | null;
}

/** Read once per press, because a selection handler owns no React tree to hold a query in. */
export async function readSetupReadiness(): Promise<SelectionReadiness> {
  try {
    const { data } = await whisparrSyncGetSetupCheck({ throwOnError: true });
    return {
      reason: setupBlockReason({ view: data, failed: false, refused: false }),
      limits: data,
    };
  } catch (error) {
    return {
      reason: setupBlockReason({ view: null, failed: true, refused: isPermissionRefusal(error) }),
      limits: null,
    };
  }
}
