/**
 * A route that starts a run answers with its id alone. What the run changes has to be read again
 * once it has stopped, because a read before then can report a state it is about to change.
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

const STOPPED: Record<BulkJobState, boolean> = {
  pending: false,
  running: false,
  completed: true,
  failed: true,
  cancelled: true,
};

function runHasStopped(state: BulkJobState): boolean {
  return STOPPED[state];
}

/** Backs off, so a long run does not cost more status reads than it sends requests itself. */
export function pollDelayMs(asked: number): number {
  return Math.min(500 * 2 ** Math.max(asked - 1, 0), 4000);
}

// One failed status read says nothing about the run, which goes on without this browser.
const FAILED_POLLS_BEFORE_GIVING_UP = 5;

// An answer that refuses the read, such as a job that is gone, ends the follow.
function retryStatusRead(failureCount: number, error: unknown): boolean {
  return failureCount < FAILED_POLLS_BEFORE_GIVING_UP && !(error instanceof ApiError);
}

/** @param delayMs how long to wait before the next read, given how many have answered */
export function followRunOptions(
  jobId: string | null,
  delayMs: (asked: number) => number = pollDelayMs,
) {
  return queryOptions({
    ...whisparrSyncGetJobStatusOptions({ path: { jobId: jobId ?? "" } }),
    enabled: jobId !== null,
    retry: retryStatusRead,
    // Not Infinity, because Cove invalidates every query when a job ends. The server lets a stopped run go
    // after a while, so reading it again would replace the result with an error.
    staleTime: "static",
    refetchInterval: ({ state }) => {
      const over =
        state.status === "error" || (state.data !== undefined && runHasStopped(state.data.status));
      return over ? false : delayMs(state.dataUpdateCount);
    },
  });
}

/** Also where the page that started the run is gone by then. */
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
 * For a caller outside React, which has no QueryClient to follow the run through. A run that failed
 * or was cancelled settles too, because it can have acted on part of the selection.
 *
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
