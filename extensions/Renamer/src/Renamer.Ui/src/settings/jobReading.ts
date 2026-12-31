import type { JobInfo } from "@cove/host/api/types";

export type FollowedJob = Pick<JobInfo, "status" | "progress" | "subTask" | "error" | "etaSeconds">;

/**
 * The clock starts again whenever the progress or the job's message changes. A rename stays at zero
 * while it plans the library, and only its message counts up. It must stay above the longest silent
 * step, the write at the end of a library-sized scan.
 */
export const JOB_STALL_BUDGET_MS = 10 * 60 * 1000;

const RATE_SMOOTHING = 0.3;

// The first rate only seeds the average.
const MIN_RATES = 2;

export interface JobReading {
  job: FollowedJob;
  readAtMs: number;
  /** When the progress, in either direction, or the message last changed. */
  movedAtMs: number;
  stalled: boolean;
  /** The highest so far. Cove can lower a job's progress, and a bar must not go back. */
  furthest: number;
  /** Progress per second, as a moving average. */
  rate: number;
  rateCount: number;
}

export function nextReading(
  before: JobReading | undefined,
  job: FollowedJob,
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
  const silent = gained === 0 && job.subTask === before.job.subTask;
  const movedAtMs = silent ? before.movedAtMs : nowMs;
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
 * Cove's own estimate is a slow moving average that starts from the first step, so a slow first
 * step reads as hours on a scan that takes seconds. It stands in until there is a measured rate.
 */
export function secondsLeft({ job, rate, rateCount }: JobReading): number | null {
  const measured = rateCount >= MIN_RATES && job.progress > 0 && job.progress < 1;
  return measured ? (1 - job.progress) / rate : (job.etaSeconds ?? null);
}

/**
 * `stopped`: the job says that it ended early. `unconfirmed`: the page gave up, and the job may
 * still be running and may have renamed files.
 */
export type JobEnding =
  | { kind: "completed" }
  | { kind: "stopped"; detail: string }
  | { kind: "unconfirmed"; detail: string };

/**
 * Null while the job runs. A status that this page does not know counts as running, and never as
 * success.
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
