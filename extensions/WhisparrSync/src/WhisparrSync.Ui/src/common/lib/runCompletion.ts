/**
 * Waiting for a background run this browser started to stop.
 *
 * A route that enqueues answers with the run's id and nothing about its result: the run is carried
 * out afterwards, one entity at a time. Anything a caller shows that the run changes has to be read
 * again once it has stopped, and reading it before then reports a state the next entity is about to
 * leave.
 */
import { queryOptions, QueryObserver, type QueryClient } from "@tanstack/react-query";
import { ApiError } from "@cove-extensions/ui-shared/extensionRequest";

import {
  whisparrSyncGetJobStatus,
  whisparrSyncGetJobStatusOptions,
  type BulkJobState,
  type BulkJobStatus,
} from "../../wire";
import { followedRun } from "./run";

/** The states a run stops in. Total by type, so a state added to the wire enum fails this build. */
const STOPPED: Record<BulkJobState, boolean> = {
  pending: false,
  running: false,
  completed: true,
  failed: true,
  cancelled: true,
};

export function runHasStopped(state: BulkJobState): boolean {
  return STOPPED[state];
}

/**
 * How long to wait before asking about a run again, given how many times it has been asked.
 *
 * Backs off, because a run over a hundred entities is one outbound request per entity and asking
 * every half second would spend more requests polling than the run itself sends.
 */
export function pollDelayMs(asked: number): number {
  return Math.min(500 * 2 ** Math.max(asked - 1, 0), 4000);
}

// One failed status read says nothing about the run, which goes on without this browser. This many in
// a row say Cove no longer answers for it.
const FAILED_POLLS_BEFORE_GIVING_UP = 5;

// A status read that got no answer is sent again. An answer that refuses it, such as a job that is
// gone, ends the follow.
function retryStatusRead(failureCount: number, error: unknown): boolean {
  return failureCount < FAILED_POLLS_BEFORE_GIVING_UP && !(error instanceof ApiError);
}

/**
 * The query that follows the run `jobId` until it stops, or that stays idle while it is null.
 *
 * @param delayMs how long to wait before the next read, given how many have answered
 */
export function followRunOptions(
  jobId: string | null,
  delayMs: (asked: number) => number = pollDelayMs,
) {
  return queryOptions({
    ...whisparrSyncGetJobStatusOptions({ path: { jobId: jobId ?? "" } }),
    enabled: jobId !== null,
    retry: retryStatusRead,
    // A stopped run's status does not change, and one read again after the server let it go would
    // report a run that had finished as one that failed.
    staleTime: Infinity,
    refetchInterval: ({ state }) => {
      const over =
        state.status === "error" || (state.data !== undefined && runHasStopped(state.data.status));
      return over ? false : delayMs(state.dataUpdateCount);
    },
  });
}

/**
 * Calls `act` once the run that `followRunOptions` follows is over, also where the page that started
 * it is gone by then.
 */
export function whenFollowedRunEnds(
  queryClient: QueryClient,
  jobId: string,
  act: () => void,
): void {
  const stop = new QueryObserver(queryClient, followRunOptions(jobId)).subscribe((read) => {
    if (followedRun(jobId, read)?.kind === "underWay") return;
    stop();
    act();
  });
}

/**
 * Settles once the run has stopped, or once Cove no longer answers for it.
 *
 * A run that failed or was cancelled settles too, because it may have acted on part of the
 * selection before it stopped. There is no limit on how long a run may take: one that still reads as
 * running is still changing what is on screen.
 *
 * For a caller outside React, which has no QueryClient to follow the run through.
 *
 * @param jobId the run to wait for.
 * @returns the status it stopped with, or null where Cove no longer answers for it.
 */
export async function whenRunEnds(jobId: string): Promise<BulkJobStatus | null> {
  let failedInARow = 0;
  for (let asked = 1; ; asked++) {
    await new Promise((settle) => setTimeout(settle, pollDelayMs(asked)));

    try {
      const { data: status } = await whisparrSyncGetJobStatus({
        path: { jobId },
        throwOnError: true,
      });
      if (runHasStopped(status.status)) return status;
      failedInARow = 0;
    } catch (error) {
      failedInARow++;
      if (!retryStatusRead(failedInARow, error)) return null;
    }
  }
}
