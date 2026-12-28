import { useCallback, type Dispatch } from "react";
import { useMutation, useQueryClient } from "@tanstack/react-query";

import {
  whisparrSyncGetMonitoringQueryKey,
  whisparrSyncTrackMissingEntry,
  type MissingEntryMode,
  type WhisparrEntityKind,
} from "../wire";
import { OWN_FEEDBACK } from "../common/lib/ownFeedback";
import { pressOf } from "../common/lib/pressLogic";
import { useRereadSetupOnRefusal } from "../common/lib/useSetup";
import type { AddPress } from "./missingEntryLogic";
import type { MissingEvent } from "./missingPressLogic";
import { useMarkPagesStale } from "./useMissingPage";

export interface EntryAdd {
  readonly press: AddPress;
  readonly add: (mode: MissingEntryMode) => void;
  /** So why the last add failed does not stand beside the panel of ways to add. */
  readonly clear: () => void;
}

export function useEntryAdd(
  kind: WhisparrEntityKind,
  coveId: number,
  dispatch: Dispatch<MissingEvent>,
): EntryAdd {
  const queryClient = useQueryClient();
  const markPagesStale = useMarkPagesStale(kind, coveId);
  const readAgain = useCallback(() => {
    markPagesStale();
    return queryClient.invalidateQueries({
      queryKey: whisparrSyncGetMonitoringQueryKey({ path: { kind, coveId } }),
    });
  }, [markPagesStale, queryClient, kind, coveId]);

  const mutation = useMutation({
    mutationFn: async (mode: MissingEntryMode) =>
      (
        await whisparrSyncTrackMissingEntry({
          path: { kind, coveId },
          body: { mode },
          throwOnError: true,
        })
      ).data,
    meta: OWN_FEEDBACK,
    onSuccess: (answer) => {
      // An add that was not confirmed may have taken.
      if (answer.outcome !== "notAdded") dispatch({ type: "scenesAsked", at: Date.now() });
    },
    // Awaited, so the add stays in flight until the tab can say why Cove did not take it.
    onError: useRereadSetupOnRefusal(),
    // After a failure too: the add can reach Whisparr and its answer not reach the browser. Awaited,
    // so the add stays in flight until the entity no longer reads as one to add.
    onSettled: readAgain,
  });

  return { press: pressOf(mutation), add: mutation.mutate, clear: mutation.reset };
}
