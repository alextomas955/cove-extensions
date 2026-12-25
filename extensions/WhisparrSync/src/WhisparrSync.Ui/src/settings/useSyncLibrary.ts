/**
 * The sync section's data layer: one read on mount, the count it can start, the poll that watches
 * that count, and the run it can enqueue and the poll that watches it.
 *
 * The mount read only returns counts the server already holds. Nothing counts and nothing syncs
 * on mount.
 */
import { useCallback, useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";

import { OWN_FEEDBACK } from "../common/lib/ownFeedback";
import { pollDelayMs, retryStatusRead, runHasStopped } from "../common/lib/runCompletion";
import { useRereadSetupOnRefusal } from "../common/lib/useSetupReadiness";

import {
  whisparrSyncGetJobStatus,
  whisparrSyncGetJobStatusOptions,
  whisparrSyncGetSyncPreviewOptions,
  whisparrSyncGetSyncPreviewQueryKey,
  whisparrSyncStartSyncPreviewMutation,
  whisparrSyncStartSyncRunMutation,
  type SyncPreviewRead,
  type SyncPreviewView,
} from "../wire";
import type { AsyncRead } from "../common/ui/asyncRegionLogic";

// A constant rather than a stored preference. Remembering the choice would monitor a library on a
// visit where nobody chose to.
const MONITOR_ALSO_ON_LOAD = false;

// No client-side timeout beside this. The job's own failure is the terminal state, and a timer
// that gave up first would report a failure the run had not had.
const POLL_MS = 1500;

const PREVIEW_KEY = whisparrSyncGetSyncPreviewQueryKey();

/** What a sync this page started reported when it completed. */
export interface SyncRunResult {
  /** The job's own summary line. */
  readonly summary: string;
  /** Whether any scene failed. */
  readonly partial: boolean;
}

export interface UseSyncLibrary {
  readonly read: SyncPreviewRead | null;
  /**
   * The counts to show: the ones read, or while a sync runs or its count after did not finish, the
   * last ones this page read before it.
   */
  readonly counts: SyncPreviewView | null;
  readonly preview: AsyncRead;
  readonly counting: boolean;
  readonly count: () => void;
  /** Whether the count the last sync took when it ended did not finish, and no count started since. */
  readonly recountFailed: boolean;
  /** Whether a library sync is in flight, as the last read answered or as this page started it. */
  readonly syncRunning: boolean;
  /**
   * Whether the run this page started stopped with a status other than completed. A status read
   * that failed is not counted: it says nothing about how the run ended.
   */
  readonly runFailed: boolean;
  /** What the run this page started reported when it completed, or null. */
  readonly runResult: SyncRunResult | null;
  /** The monitor choice as it stands, off on every load. */
  readonly monitorAlso: boolean;
  readonly chooseMonitorAlso: (checked: boolean) => void;
  /** Whether the enqueue request itself is in flight. */
  readonly starting: boolean;
  /** Whether the enqueue was refused, in which case nothing was changed. */
  readonly refused: boolean;
  readonly sync: () => void;
}

export function useSyncLibrary(): UseSyncLibrary {
  const queryClient = useQueryClient();
  const [countJob, setCountJob] = useState<string | null>(null);
  const [countRefusedAt, setCountRefusedAt] = useState<number | null>(null);
  const [monitorAlso, setMonitorAlso] = useState(MONITOR_ALSO_ON_LOAD);
  const [syncJob, setSyncJob] = useState<string | null>(null);
  const [lastCounts, setLastCounts] = useState<SyncPreviewView | null>(null);

  const jobQuery = useQuery({
    ...whisparrSyncGetJobStatusOptions({ path: { jobId: countJob ?? "" } }),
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
    enabled: countJob !== null,
    // A job the server can no longer find is a count that did not finish, at once.
    retry: retryStatusRead,
    // A stopped job's status does not change, and a job read again after the server let it go
    // would report a count that had finished as one that failed.
    staleTime: Infinity,
    refetchInterval: (query) =>
      query.state.status === "error" ||
      (query.state.data !== undefined && runHasStopped(query.state.data.status))
        ? false
        : POLL_MS,
  });

  const { mutate: enqueueCount, isPending: enqueuingCount } = useMutation({
    ...whisparrSyncStartSyncPreviewMutation(),
    meta: OWN_FEEDBACK,
  });

  const job = jobQuery.data;
  const jobStopped = jobQuery.isError || (job !== undefined && runHasStopped(job.status));
  const counting = enqueuingCount || (countJob !== null && !jobStopped);

  let countFailedAt = countRefusedAt;
  if (countJob !== null && jobQuery.isError) countFailedAt = jobQuery.errorUpdatedAt;
  else if (countJob !== null && jobStopped && job?.status !== "completed")
    countFailedAt = jobQuery.dataUpdatedAt;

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

  const count = useCallback(() => {
    if (counting) return;
    setCountJob(null);
    setCountRefusedAt(null);
    enqueueCount(
      {},
      {
        onSuccess: (enqueued) => {
          if (enqueued.jobId === null) setCountRefusedAt(Date.now());
          else setCountJob(enqueued.jobId);
        },
        onError: () => {
          setCountRefusedAt(Date.now());
        },
      },
    );
  }, [counting, enqueueCount]);

  // The run goes on after the enqueue answers. Without this poll the counts beside it, and the
  // control's own state, stay at what they were before the run for as long as the page is open, so
  // a reader is left unable to tell a long run from one that never started. A status that cannot be
  // read any more ends the wait as well, because the host's own job drawer reports the run.
  const syncJobQuery = useQuery({
    ...whisparrSyncGetJobStatusOptions({ path: { jobId: syncJob ?? "" } }),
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
    enabled: syncJob !== null,
    retry: retryStatusRead,
    staleTime: Infinity,
    refetchInterval: (query) =>
      query.state.status === "error" ||
      (query.state.data !== undefined && runHasStopped(query.state.data.status))
        ? false
        : pollDelayMs(query.state.dataUpdateCount),
  });
  const syncStopped =
    syncJobQuery.isError ||
    (syncJobQuery.data !== undefined && runHasStopped(syncJobQuery.data.status));

  const rereadSetup = useRereadSetupOnRefusal();
  const startRun = useMutation({
    ...whisparrSyncStartSyncRunMutation(),
    meta: OWN_FEEDBACK,
    onError: rereadSetup,
  });
  const { mutate: enqueueRun, isPending: starting } = startRun;

  const sync = useCallback(() => {
    if (starting) return;
    setSyncJob(null);
    // The run forgets the counts and takes them again when it ends, so a failed count before it no
    // longer describes anything.
    setCountJob(null);
    setCountRefusedAt(null);
    enqueueRun(
      { body: { alsoMonitor: monitorAlso } },
      {
        onSuccess: (enqueued) => {
          if (enqueued.jobId === null) return;
          setSyncJob(enqueued.jobId);
          void queryClient.invalidateQueries({ queryKey: PREVIEW_KEY });
        },
      },
    );
  }, [enqueueRun, monitorAlso, queryClient, starting]);

  // A failed mount read leaves the preview empty rather than failed, because the count control
  // beside it is the way on from both.
  const read = previewQuery.data ?? null;
  const readCounts = read?.view ?? null;
  if (readCounts !== null && readCounts !== lastCounts) setLastCounts(readCounts);
  // A count started from this page answers for itself from then on.
  const recountFailed =
    (read?.recountFailed ?? false) && countJob === null && countRefusedAt === null && !counting;
  const syncRunning = (read?.syncRunning ?? false) || (syncJob !== null && !syncStopped);
  // The server forgets the counts while a run takes them again, so the figures stay as they were
  // rather than leaving the section while the run lasts.
  const counts = readCounts ?? (syncRunning || recountFailed ? lastCounts : null);
  const preview: AsyncRead = {
    reading: counting || previewQuery.isPending,
    // A failed count stands until the next count or run starts. The counts are read again whenever
    // the window regains focus, and a later read of no counts would otherwise erase the failure.
    failed: countFailedAt !== null || recountFailed,
    hasContent: counts !== null,
  };
  const run = syncJob === null ? undefined : syncJobQuery.data;

  return {
    read,
    counts,
    preview,
    counting,
    count,
    recountFailed,
    syncRunning,
    runFailed: run !== undefined && runHasStopped(run.status) && run.status !== "completed",
    runResult:
      run?.status === "completed" && run.summary !== null
        ? {
            summary: run.summary,
            // A sync counts a scene Whisparr already had as skipped, which is not a fault.
            partial: (run.entitiesRefused ?? 0) > 0,
          }
        : null,
    monitorAlso,
    chooseMonitorAlso: setMonitorAlso,
    starting,
    refused: startRun.isError || startRun.data?.jobId === null,
    sync,
  };
}
