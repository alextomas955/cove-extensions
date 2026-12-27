/** What a job's status reads add up to: how far it is, how fast it moves and how it ended. */

import type { RenamerJobStatus } from "../wire";

/**
 * How long a job may report no new progress before the page stops waiting. The clock restarts
 * whenever progress moves, so a whole-library rename that keeps reporting is never abandoned. It must
 * stay above the longest silent step, the write at the end of a library-sized scan.
 */
export const JOB_STALL_BUDGET_MS = 10 * 60 * 1000;

// The newest rate's weight in the moving average.
const RATE_SMOOTHING = 0.3;

// Rates folded into the average before it is used; the first only seeds it, unsmoothed.
const MIN_RATES = 2;

/** The latest status read, with what the reads before it say. */
export interface JobReading {
  job: RenamerJobStatus;
  readAtMs: number;
  /** When progress last changed, in either direction. */
  movedAtMs: number;
  stalled: boolean;
  /** The highest progress so far. The host can revise progress down, and a bar must not go back. */
  furthest: number;
  /** Progress per second, as a moving average of the rate between two reads. */
  rate: number;
  rateCount: number;
}

export function nextReading(
  before: JobReading | undefined,
  job: RenamerJobStatus,
  nowMs: number,
): JobReading {
  if (before === undefined) {
    return {
      job,
      readAtMs: nowMs,
      movedAtMs: nowMs,
      stalled: false,
      furthest: job.progress,
      rate: 0,
      rateCount: 0,
    };
  }

  const gained = job.progress - before.job.progress;
  const seconds = (nowMs - before.readAtMs) / 1000;
  const movedAtMs = gained === 0 ? before.movedAtMs : nowMs;
  const next = {
    job,
    readAtMs: nowMs,
    movedAtMs,
    stalled: nowMs - movedAtMs >= JOB_STALL_BUDGET_MS,
    furthest: Math.max(before.furthest, job.progress),
  };
  if (gained <= 0 || seconds <= 0) {
    return { ...next, rate: before.rate, rateCount: before.rateCount };
  }

  const latest = gained / seconds;
  return {
    ...next,
    rate:
      before.rateCount === 0
        ? latest
        : RATE_SMOOTHING * latest + (1 - RATE_SMOOTHING) * before.rate,
    rateCount: before.rateCount + 1,
  };
}

/**
 * Seconds left, from the measured rate. The host's own estimate averages from the start of the job,
 * so a slow first step reads as hours on a scan that takes seconds. It stands in until there is a
 * rate to use.
 */
export function secondsLeft({ job, rate, rateCount }: JobReading): number | null {
  const measured = rateCount >= MIN_RATES && job.progress > 0 && job.progress < 1;
  return measured ? (1 - job.progress) / rate : job.etaSeconds;
}

/**
 * How a followed job ended. `stopped` is the job's own word that the work ended early. `unconfirmed`
 * is the page giving up on a job that may still be running and may already have renamed files.
 */
export type JobEnding =
  | { kind: "completed" }
  | { kind: "stopped"; detail: string }
  | { kind: "unconfirmed"; detail: string };

/**
 * The ending that `read` shows, or null while the job runs. A status this page does not know counts
 * as running, never as success, so it ends as unconfirmed.
 */
export function jobEnding(read: {
  data: JobReading | undefined;
  isError: boolean;
}): JobEnding | null {
  if (read.isError) {
    return {
      kind: "unconfirmed",
      detail:
        "Cove stopped answering when asked about this job. It may still be running, so check your library before trying again",
    };
  }
  if (read.data === undefined) return null;

  const { job, stalled } = read.data;
  if (job.status === "completed") return { kind: "completed" };
  if (job.status === "failed" || job.status === "cancelled") {
    return { kind: "stopped", detail: job.error ?? "the job did not complete" };
  }
  if (stalled) {
    return {
      kind: "unconfirmed",
      detail:
        "the job stopped reporting progress. It may still be running, so check your library before trying again",
    };
  }
  return null;
}
