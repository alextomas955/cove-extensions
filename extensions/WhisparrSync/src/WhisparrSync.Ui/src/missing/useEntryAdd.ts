import { useCallback, type Dispatch } from "react";
import { useMutation, useQueryClient } from "@tanstack/react-query";

import {
  whisparrSyncGetMonitoringQueryKey,
  whisparrSyncTrackMissingEntry,
  type MissingEntryMode,
  type WhisparrEntityKind,
} from "../wire";
import { keptRuns } from "../common/lib/keptRuns";
import { monitoringChosen, useNewReleasesJob } from "../common/lib/newReleasesJob";
import { OWN_FEEDBACK } from "../common/lib/ownFeedback";
import { pressOf } from "../common/lib/pressLogic";
import type { Run } from "../common/lib/run";
import { useRereadSetupOnRefusal } from "../common/lib/useSetup";
import type { AddPress } from "./missingEntryLogic";
import type { MissingEvent } from "./missingPressLogic";
import { useMarkPagesStale } from "./useMissingPage";

export interface EntryAdd {
  readonly press: AddPress;
  /** The job that monitors a performer's new releases, until another choice overrules it. */
  readonly run: Run | null;
  readonly add: (mode: MissingEntryMode) => void;
  /** So why the last add failed does not stand beside the panel of ways to add. */
  readonly clear: () => void;
}

const runs = keptRuns<AddPress>("missingEntry");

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
    onSuccess: (answer, sent) => {
      // An add that was not confirmed may have taken.
      if (answer.outcome !== "notAdded") dispatch({ type: "scenesAsked", at: Date.now() });
      const jobId = answer.jobId ?? null;
      monitoringChosen(queryClient, [kind, coveId], answer.refusal.kind, jobId);
      runs.started(
        queryClient,
        [kind, coveId],
        { kind: "answered", sent, answer },
        () => void readAgain(),
      );
    },
    // Awaited, so the add stays in flight until the tab can say why Cove did not take it.
    onError: useRereadSetupOnRefusal(),
    // After a failure too: the add can reach Whisparr and its answer not reach the browser. Awaited,
    // so the add stays in flight until the entity no longer reads as one to add.
    onSettled: readAgain,
  });

  const press = runs.usePress([kind, coveId], pressOf(mutation));
  const { run } = runs.useRun([kind, coveId], press);

  const newReleases = useNewReleasesJob(kind, coveId);
  const overruled = press.kind === "answered" && press.answer.jobId !== newReleases.jobId;

  return {
    press,
    run: overruled ? null : run,
    add: mutation.mutate,
    clear: mutation.reset,
  };
}
