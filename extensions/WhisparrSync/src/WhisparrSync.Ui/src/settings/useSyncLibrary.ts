/**
 * The sync section's data layer: one read on mount, the count it can start, the poll that watches
 * that count, and the run it can enqueue and the poll that watches it.
 *
 * The mount read only returns counts the server already holds. Nothing counts and nothing syncs
 * on mount.
 */
import { useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";

import { OWN_FEEDBACK } from "../common/lib/ownFeedback";
import { pressOf } from "../common/lib/pressLogic";
import { followRunOptions, pollDelayMs, runHasStopped } from "../common/lib/runCompletion";
import { followedRun, type FollowedRun, type RunReport } from "../common/lib/runReport";
import { useRereadSetupOnRefusal } from "../common/lib/useSetup";

import {
  whisparrSyncGetJobStatus,
  whisparrSyncGetSyncPreviewOptions,
  whisparrSyncGetSyncPreviewQueryKey,
  whisparrSyncStartSyncPreviewMutation,
  whisparrSyncStartSyncRunMutation,
  type SyncPreviewView,
} from "../wire";
import { deriveAsyncRegionState } from "../common/ui/asyncRegionLogic";

// A constant rather than a stored preference. Remembering the choice would monitor a library on a
// visit where nobody chose to.
const MONITOR_ALSO_ON_LOAD = false;

// No client-side timeout beside this. The job's own failure is the terminal state, and a timer
// that gave up first would report a failure the run had not had.
const POLL_MS = 1500;

const PREVIEW_KEY = whisparrSyncGetSyncPreviewQueryKey();

/** How a sync this page started ended. */
export interface SyncRunResult {
  /**
   * An error is a sync that failed. A warning is one that was cancelled, that left something undone or
   * whose result is not known.
   */
  readonly kind: "success" | "warning" | "error";
  readonly line: string;
}

export type UseSyncLibrary = ReturnType<typeof useSyncLibrary>;

const RESULT_KIND: Record<RunReport["tone"], SyncRunResult["kind"]> = {
  failed: "error",
  problem: "warning",
  info: "success",
};

function resultOf(run: FollowedRun | null): SyncRunResult | null {
  return run?.state === "ended" ? { kind: RESULT_KIND[run.tone], line: run.line } : null;
}

export function useSyncLibrary() {
  const queryClient = useQueryClient();
  const [monitorAlso, setMonitorAlso] = useState(MONITOR_ALSO_ON_LOAD);

  const startCount = useMutation({
    ...whisparrSyncStartSyncPreviewMutation(),
    meta: OWN_FEEDBACK,
  });
  const countJob = startCount.data?.jobId ?? null;

  const jobQuery = useQuery({
    ...followRunOptions(countJob, () => POLL_MS),
    // The read that sees the count complete also reads the counts again, so a failed re-read fails
    // the count and the new counts arrive with its end.
    queryFn: async ({ signal }) => {
      const { data: job } = await whisparrSyncGetJobStatus({
        path: { jobId: countJob ?? "" },
        signal,
        throwOnError: true,
      });
      if (job.status === "completed")
        await queryClient.refetchQueries({ queryKey: PREVIEW_KEY }, { throwOnError: true });
      return job;
    },
  });

  const job = jobQuery.data;
  const jobStopped = jobQuery.isError || (job !== undefined && runHasStopped(job.status));
  const counting = startCount.isPending || (countJob !== null && !jobStopped);
  const countFailed =
    startCount.isError ||
    startCount.data?.jobId === null ||
    jobQuery.isError ||
    (jobStopped && job?.status !== "completed");

  // The same read carries the counts and the run flag, so the two cannot disagree. Only a finished
  // count changes the counts the server holds, so a read while one runs refreshes the flag alone. A
  // failed read keeps the last answer, because the server refuses a second run regardless. While the
  // flag stands it is read again, because nothing else reports the end of a run this page did not
  // start.
  const previewQuery = useQuery({
    ...whisparrSyncGetSyncPreviewOptions(),
    refetchInterval: (query) => {
      if (counting) return POLL_MS;
      return query.state.data?.syncRunning === true
        ? pollDelayMs(query.state.dataUpdateCount)
        : false;
    },
  });

  const rereadSetup = useRereadSetupOnRefusal();
  const startRun = useMutation({
    ...whisparrSyncStartSyncRunMutation(),
    meta: OWN_FEEDBACK,
    onSuccess: (enqueued) => {
      if (enqueued.jobId !== null) void queryClient.invalidateQueries({ queryKey: PREVIEW_KEY });
    },
    onError: rereadSetup,
  });
  const syncJob = startRun.data?.jobId ?? null;

  // The run goes on after the enqueue answers. Without this poll the counts beside it, and the
  // control's own state, stay at what they were before the run for as long as the page is open, so
  // a reader is left unable to tell a long run from one that never started. A status that cannot be
  // read any more ends the wait as well, because the host's own job drawer reports the run.
  const syncJobQuery = useQuery({
    ...followRunOptions(syncJob),
    queryFn: async ({ signal }) => {
      try {
        const { data: run } = await whisparrSyncGetJobStatus({
          path: { jobId: syncJob ?? "" },
          signal,
          throwOnError: true,
        });
        if (runHasStopped(run.status)) void queryClient.refetchQueries({ queryKey: PREVIEW_KEY });
        return run;
      } catch (error) {
        void queryClient.refetchQueries({ queryKey: PREVIEW_KEY });
        throw error;
      }
    },
  });
  const syncStopped =
    syncJobQuery.isError ||
    (syncJobQuery.data !== undefined && runHasStopped(syncJobQuery.data.status));

  // A failed mount read leaves the preview empty rather than failed, because the count control
  // beside it is the way on from both.
  const read = previewQuery.data;
  const readCounts = read?.view ?? null;
  // The server forgets the counts when a sync starts, so they are kept here for the case that the
  // count after it does not finish.
  const [lastCounts, setLastCounts] = useState<SyncPreviewView | null>(null);
  if (readCounts !== null && readCounts !== lastCounts) setLastCounts(readCounts);
  // A count started from this page answers for itself from then on.
  const recountFailed = read?.recountFailed === true && startCount.isIdle;
  const counts = readCounts ?? (recountFailed ? lastCounts : null);

  return {
    /** When a library run last finished, null where none has, or undefined until that is known. */
    lastSyncedAt: read?.lastSyncedAt,
    /**
     * The counts to show: the ones read, or while the count after a sync did not finish, the last
     * ones this page read before it.
     */
    counts,
    preview: deriveAsyncRegionState({
      reading: counting || previewQuery.isPending,
      // A failed count stands until the next count or run starts. The counts are read again whenever
      // the window regains focus, and a later read of no counts would otherwise erase the failure.
      failed: countFailed || recountFailed,
      hasContent: counts !== null,
    }),
    counting,
    count: () => {
      if (!counting) startCount.mutate({});
    },
    /** Whether the count the last sync took when it ended did not finish, and no count started since. */
    recountFailed,
    /** Whether a library sync is in flight, as the last read answered or as this page started it. */
    syncRunning: read?.syncRunning === true || (syncJob !== null && !syncStopped),
    /** How the run this page started ended, or that its result could not be read. Null until then. */
    runResult: resultOf(followedRun(syncJob, syncJobQuery)),
    /** The monitor choice as it stands, off on every load. */
    monitorAlso,
    chooseMonitorAlso: setMonitorAlso,
    /** The last press that asked for a sync. An answer without a job started none. */
    press: pressOf(startRun),
    sync: () => {
      if (startRun.isPending) return;
      // The run forgets the counts and takes them again when it ends, so a failed count before it no
      // longer describes anything.
      startCount.reset();
      startRun.mutate({ body: { alsoMonitor: monitorAlso } });
    },
  };
}
