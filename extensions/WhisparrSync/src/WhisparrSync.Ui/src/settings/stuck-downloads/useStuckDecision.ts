import { useEffect, useEffectEvent } from "react";
import { useMutation, useQuery } from "@tanstack/react-query";

import {
  whisparrSyncGetStuckImportOptions,
  whisparrSyncGetStuckImportQueryKey,
  whisparrSyncImportStuckDownloadMutation,
  whisparrSyncRejectAndDeleteStuckDownload,
  whisparrSyncRejectStuckDownload,
} from "../../wire";
import { OWN_FEEDBACK } from "../../common/lib/ownFeedback";
import { pressOf } from "../../common/lib/press";
import { importState, rejectState, wasTaken, type RejectAsk, type RowState } from "./stuckRows";

const PROGRESS_INTERVAL_MS = 2_000;

/**
 * What the user decides about one download, from the press until Whisparr has done it. Each press
 * clears the one before it, so the row always shows the last.
 */
export function useStuckDecision(
  downloadId: string,
  onChange: (downloadId: string, state: RowState) => void,
) {
  const importing = useMutation({
    ...whisparrSyncImportStuckDownloadMutation(),
    meta: OWN_FEEDBACK,
  });
  const importPress = pressOf(importing);
  const progressOf = { path: { sceneId: importing.variables?.body.sceneId ?? 0 } };
  const progress = useQuery({
    ...whisparrSyncGetStuckImportOptions(progressOf),
    // Each press asks anew, so an earlier answer never stands for this one.
    queryKey: [...whisparrSyncGetStuckImportQueryKey(progressOf), importing.submittedAt] as never,
    enabled: wasTaken(importPress),
    refetchInterval: ({ state }) =>
      state.data?.state === "imported" || state.data?.state === "notImported"
        ? false
        : PROGRESS_INTERVAL_MS,
  });

  const rejecting = useMutation({
    mutationFn: async ({ heldId, deleteFiles }: RejectAsk) => {
      const reject = deleteFiles
        ? whisparrSyncRejectAndDeleteStuckDownload
        : whisparrSyncRejectStuckDownload;
      return (await reject({ body: { downloadId, heldId }, throwOnError: true })).data;
    },
    meta: OWN_FEEDBACK,
  });
  const rejectPress = pressOf(rejecting);

  const state =
    rejectPress.kind === "atRest"
      ? importState(importPress, progress.data)
      : rejectState(rejectPress);
  const submittedAt = Math.max(importing.submittedAt, rejecting.submittedAt);
  const isAtRest = importPress.kind === "atRest" && rejectPress.kind === "atRest";

  const reportChange = useEffectEvent(() => {
    onChange(downloadId, state);
  });
  useEffect(() => {
    if (!isAtRest) reportChange();
    // The time too, because an answer that comes at once leaves the kinds as they were.
  }, [submittedAt, isAtRest, importPress.kind, state.kind]);

  return {
    state,
    noAnswer: progress.isError || progress.data?.state === "notRead",
    importInto: (sceneId: number) => {
      rejecting.reset();
      importing.mutate({ body: { downloadId, sceneId } });
    },
    reject: (ask: RejectAsk) => {
      importing.reset();
      rejecting.mutate(ask);
    },
  };
}
