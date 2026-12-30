import { useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";

import { OWN_FEEDBACK } from "../../common/lib/ownFeedback";
import { pressOf } from "../../common/lib/press";
import { followedRun } from "../../common/lib/run";
import {
  followRunOptions,
  pollDelayMs,
  readJob,
  runHasStopped,
  whenFollowedRunEnds,
} from "../../common/lib/runCompletion";
import { useRereadSetupOnRefusal } from "../../common/lib/useSetup";

import {
  whisparrSyncGetSyncPreviewOptions,
  whisparrSyncGetSyncPreviewQueryKey,
  whisparrSyncStartSyncPreviewMutation,
  whisparrSyncStartSyncRunMutation,
  type SyncPreviewView,
} from "../../wire";
import { deriveAsyncRegionState } from "../../common/ui/asyncRead";

// Not remembered, or a later visit would monitor a library where nobody chose to.
const MONITOR_ALSO_ON_LOAD = false;

// No client-side timeout: it would report a failure the run had not had.
const POLL_MS = 1500;

const PREVIEW_KEY = whisparrSyncGetSyncPreviewQueryKey();

export type UseSyncLibrary = ReturnType<typeof useSyncLibrary>;

export function useSyncLibrary() {
  const queryClient = useQueryClient();
  const [monitorAlso, setMonitorAlso] = useState(MONITOR_ALSO_ON_LOAD);

  const startCount = useMutation({
    ...whisparrSyncStartSyncPreviewMutation(),
    meta: OWN_FEEDBACK,
  });
  const countJob = startCount.data?.jobId ?? null;
  const [countMetASync, setCountMetASync] = useState(false);

  const jobQuery = useQuery({
    ...followRunOptions(countJob, () => POLL_MS),
    // The same request reads the counts, so they and a failure arrive with the end of the count, or
    // with the news that Cove does not answer this account for it.
    queryFn: async ({ signal }) => {
      const rereadCounts = () =>
        queryClient.refetchQueries({ queryKey: PREVIEW_KEY }, { throwOnError: true });
      try {
        const job = await readJob(countJob, signal);
        if (runHasStopped(job)) await rereadCounts();
        return job;
      } catch (error) {
        await rereadCounts();
        throw error;
      }
    },
  });

  const countRun = followedRun(countJob, jobQuery);
  const ownCountRuns = startCount.isPending || countRun?.kind === "underWay";

  // Read again while a run or a count stands, because nothing else reports the end of one this page
  // did not start. A failed read keeps the last answer, because the server refuses a second run anyway.
  const previewQuery = useQuery({
    ...whisparrSyncGetSyncPreviewOptions(),
    refetchInterval: (query) => {
      if (ownCountRuns || query.state.data?.countRunning === true) return POLL_MS;
      return query.state.data?.syncRunning === true
        ? pollDelayMs(query.state.dataUpdateCount)
        : false;
    },
  });

  const rereadSetup = useRereadSetupOnRefusal();
  const rereadPreview = () => {
    void queryClient.invalidateQueries({ queryKey: PREVIEW_KEY });
  };
  const startRun = useMutation({
    ...whisparrSyncStartSyncRunMutation(),
    meta: OWN_FEEDBACK,
    // The run goes on long after this answer, and the server holds new counts only when it ends.
    onSuccess: ({ jobId }) => {
      rereadPreview();
      if (jobId !== null) whenFollowedRunEnds(queryClient, jobId, rereadPreview);
    },
    onError: (error) => {
      void rereadSetup(error);
    },
  });
  const syncJob = startRun.data?.jobId ?? null;
  const followed = followedRun(syncJob, useQuery(followRunOptions(syncJob)));
  // Cove need not answer this account for a sync that another one started. The preview says that it runs.
  const run =
    followed?.kind === "unknown" && startRun.data?.refusal === "alreadyRunning" ? null : followed;

  const read = previewQuery.data;
  const counting = ownCountRuns || read?.countRunning === true;
  const readCounts = read?.view ?? null;
  // The server says how a count ended, because another page can have counted or synced since. It
  // holds nothing where the connection is gone, so this page states the end of its own count then. Cove
  // need not answer this account for a count that another one started, so an end that this page cannot
  // read is a failure only where that count neither runs nor left counts.
  const countFailed =
    startCount.isError ||
    startCount.data?.jobId === null ||
    ((countRun?.kind === "unknown" || (countRun?.kind === "stopped" && !countRun.cancelled)) &&
      readCounts === null &&
      read?.countRunning !== true &&
      read?.recountFailed !== true) ||
    read?.countFailed === true;
  // The server forgets the counts when a sync starts, so they are kept here in case the count after
  // it does not finish.
  const [lastCounts, setLastCounts] = useState<SyncPreviewView | null>(null);
  if (readCounts !== null && readCounts !== lastCounts) setLastCounts(readCounts);
  const recountFailed = read?.recountFailed === true && !ownCountRuns && !countFailed;
  const counts = readCounts ?? (recountFailed ? lastCounts : null);

  return {
    /** Null where no run finished, undefined until that is known. */
    lastSyncedAt: read?.lastSyncedAt,
    lastSyncUnfinished: read?.lastSyncUnfinished === true,
    /** The last counts read before a sync, where the count after it did not finish. */
    counts,
    preview: deriveAsyncRegionState({
      reading: counting || previewQuery.isPending,
      // A failed count stands until the next count or run starts. The counts are read again whenever
      // the window regains focus, and a later read of no counts would otherwise erase the failure.
      failed: countFailed || recountFailed,
      hasContent: counts !== null,
    }),
    counting,
    /** Of the sync while one runs, otherwise of the count. Null until its scenes are known. */
    progress: read?.progress ?? null,
    count: () => {
      if (counting) return;
      setCountMetASync(false);
      startCount.mutate(
        {},
        {
          // A sync that this page did not know of runs, and it counts when it ends.
          onSuccess: ({ refusal }) => {
            if (refusal !== "alreadyRunning") return;
            setCountMetASync(true);
            startCount.reset();
            rereadPreview();
          },
        },
      );
    },
    countMetASync,
    /** A count this page started ended early, so the counts are of another one. */
    ownCountStopped: countRun?.kind === "stopped",
    recountFailed,
    syncRunning: read?.syncRunning === true || run?.kind === "underWay",
    run,
    monitorAlso,
    chooseMonitorAlso: setMonitorAlso,
    press: pressOf(startRun),
    sync: () => {
      if (startRun.isPending) return;
      setCountMetASync(false);
      // The run forgets the counts and takes them again when it ends, so a failed count before it no
      // longer describes anything.
      startCount.reset();
      startRun.mutate({ body: { alsoMonitor: monitorAlso } });
    },
  };
}
