/** Sends what the person decided about the rename settings Cove turned off in Whisparr. */
import { useMutation, useQueryClient } from "@tanstack/react-query";

import {
  whisparrSyncActOnRenamingMutation,
  whisparrSyncGetSetupCheckQueryKey,
  type RenamingAction,
  type RenamingActionRequest,
  type RenamingActionResult,
  type SetupCheckView,
} from "../wire";
import { OWN_FEEDBACK } from "../common/lib/ownFeedback";
import { pressOf, type Press } from "../common/lib/pressLogic";
import { useRereadSetupOnRefusal } from "../common/lib/useSetup";

export type RenamingPress = Press<{ body: RenamingActionRequest }, RenamingActionResult>;

export function useRenamingAction(): {
  readonly press: RenamingPress;
  readonly act: (action: RenamingAction) => void;
} {
  const queryClient = useQueryClient();
  const rereadSetup = useRereadSetupOnRefusal();
  const acting = useMutation({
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
    press: pressOf(acting),
    act: (action) => {
      if (!acting.isPending) acting.mutate({ body: { action } });
    },
  };
}
