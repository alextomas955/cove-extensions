/**
 * Waiting for a background run this browser started to stop.
 *
 * A route that enqueues answers with the run's id and nothing about its result: the run is carried
 * out afterwards, one entity at a time. Anything a caller shows that the run changes has to be read
 * again once it has stopped, and reading it before then reports a state the next entity is about to
 * leave.
 */
import { ApiError } from "@cove-extensions/ui-shared/extensionRequest";

import { whisparrSyncGetJobStatus, type BulkJobState } from "../../wire";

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

/**
 * The `retry` of a query that follows a run. A status read that got no answer is sent again. An
 * answer that refuses it, such as a job that is gone, ends the follow.
 */
export function retryStatusRead(failureCount: number, error: unknown): boolean {
  return failureCount < FAILED_POLLS_BEFORE_GIVING_UP && !(error instanceof ApiError);
}

/**
 * Settles once the run has stopped, or once several polls in a row have failed.
 *
 * A run that failed or was cancelled settles too, because it may have acted on part of the
 * selection before it stopped. There is no limit on how long a run may take: one that still reads as
 * running is still changing what is on screen.
 *
 * @param jobId the run to wait for.
 */
export async function whenRunEnds(jobId: string): Promise<void> {
  let failedInARow = 0;
  for (let asked = 1; failedInARow < FAILED_POLLS_BEFORE_GIVING_UP; asked++) {
    await new Promise((settle) => setTimeout(settle, pollDelayMs(asked)));

    try {
      const { data: status } = await whisparrSyncGetJobStatus({
        path: { jobId },
        throwOnError: true,
      });
      if (runHasStopped(status.status)) return;
      failedInARow = 0;
    } catch {
      failedInARow++;
    }
  }
}
