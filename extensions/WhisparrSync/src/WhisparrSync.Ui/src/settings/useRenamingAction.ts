/** Sends what the person decided about the rename settings Cove turned off in Whisparr. */
import { useMutation, useQueryClient } from "@tanstack/react-query";

import {
  whisparrSyncActOnRenamingMutation,
  whisparrSyncGetSetupCheckQueryKey,
  type RenamingAction,
  type RenamingActionOutcome,
  type SetupCheckView,
} from "../wire";
import { OWN_FEEDBACK } from "../common/lib/ownFeedback";
import { useRereadSetupOnRefusal } from "../common/lib/useSetupReadiness";

export interface UseRenamingAction {
  /** The action still on its way, or null. */
  readonly acting: RenamingAction | null;
  /** What came of the last action, or null before one answered. */
  readonly answered: { action: RenamingAction; outcome: RenamingActionOutcome } | null;
  /** Why the last action did not reach Cove or was refused by it, or null. */
  readonly error: unknown;
  readonly act: (action: RenamingAction) => void;
}

export function useRenamingAction(): UseRenamingAction {
  const queryClient = useQueryClient();
  const rereadSetup = useRereadSetupOnRefusal();
  const { mutate, isPending, variables, data, error } = useMutation({
    ...whisparrSyncActOnRenamingMutation(),
    meta: OWN_FEEDBACK,
    onSuccess: ({ renaming }) => {
      queryClient.setQueryData<SetupCheckView>(whisparrSyncGetSetupCheckQueryKey(), (held) =>
        held === undefined ? held : { ...held, renaming },
      );
    },
    onError: rereadSetup,
    // The File renaming check reads the same two settings.
    onSettled: () => {
      void queryClient.invalidateQueries({ queryKey: whisparrSyncGetSetupCheckQueryKey() });
    },
  });
  return {
    acting: isPending ? variables.body.action : null,
    answered: data === undefined ? null : { action: variables.body.action, outcome: data.outcome },
    error,
    act: (action) => {
      if (!isPending) mutate({ body: { action } });
    },
  };
}
