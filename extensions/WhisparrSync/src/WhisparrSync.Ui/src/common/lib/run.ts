import type { JobInfo } from "@cove/host/api/types";
import type { UseQueryResult } from "@tanstack/react-query";

import {
  PRESS_WAS_REFUSED,
  RUN_DID_NOT_FINISH,
  RUN_FINISHED,
  RUN_RESULT_NOT_READ,
  RUN_START_NOT_CONFIRMED,
  RUN_WAS_CANCELLED,
  RUN_WAS_NOT_STARTED,
} from "../ui/copy";
import type { Outcome } from "../ui/OutcomeLine";
import type { FailedPress } from "./press";

export type FollowedJob = Pick<
  JobInfo,
  "status" | "error" | "summary" | "unitsSucceeded" | "unitsFailed" | "unitsSkipped"
>;

export function startFailure(press: FailedPress<unknown>): Outcome {
  if (press.kind === "refused") return { mark: "problem", sentence: PRESS_WAS_REFUSED[press.by] };
  return {
    mark: "problem",
    sentence: press.notTaken ? RUN_WAS_NOT_STARTED : RUN_START_NOT_CONFIRMED,
  };
}

/** Its line is the job's own, or ours where the job wrote none. */
export type EndedRun = { readonly line: string } & (
  | { readonly kind: "done" }
  /** It counted no item. Its line says why, or what it did that it does not count. */
  | { readonly kind: "nothingToDo" }
  /** It left an item undone: one that failed, or only ones it had nothing to do for. */
  | { readonly kind: "partly"; readonly failed: boolean }
  /** Also where a setup check kept it from starting. */
  | { readonly kind: "stopped"; readonly cancelled: boolean }
  /** Cove no longer answers for it, and it can still run. */
  | { readonly kind: "unknown" }
);

export type Run = { readonly kind: "underWay"; readonly queued: boolean } | EndedRun;

/** @param status null where Cove no longer answers for the job */
export function runOf(status: FollowedJob | null): Run {
  switch (status?.status) {
    case undefined:
      return { kind: "unknown", line: RUN_RESULT_NOT_READ };
    case "pending":
      return { kind: "underWay", queued: true };
    case "running":
      return { kind: "underWay", queued: false };
    case "completed":
      return completedRun(status, status.summary ?? RUN_FINISHED);
    case "failed":
      return {
        kind: "stopped",
        cancelled: false,
        line: status.summary ?? status.error ?? RUN_DID_NOT_FINISH,
      };
    case "cancelled":
      return {
        kind: "stopped",
        cancelled: true,
        line: status.summary ?? status.error ?? RUN_WAS_CANCELLED,
      };
  }
}

function completedRun(
  { unitsSucceeded, unitsFailed, unitsSkipped }: FollowedJob,
  line: string,
): EndedRun {
  const failed = (unitsFailed ?? 0) > 0;
  if (failed || (unitsSkipped ?? 0) > 0) return { kind: "partly", failed, line };
  return { kind: (unitsSucceeded ?? 0) > 0 ? "done" : "nothingToDo", line };
}

export function followedRun(
  jobId: string | null,
  { data, isError }: Pick<UseQueryResult<FollowedJob, unknown>, "data" | "isError">,
): Run | null {
  if (jobId === null) return null;
  if (isError) return runOf(null);
  return data === undefined ? { kind: "underWay", queued: false } : runOf(data);
}

export function problemIn(run: EndedRun): "problem" | null {
  switch (run.kind) {
    case "done":
    case "nothingToDo":
      return null;
    case "partly":
      return run.failed ? "problem" : null;
    case "stopped":
    case "unknown":
      return "problem";
  }
}

/** The mark beside the line of a run that is always stated. */
export function markOf(run: EndedRun): "done" | "info" | "problem" {
  return problemIn(run) ?? (run.kind === "done" ? "done" : "info");
}

/**
 * @returns null for a run that changed every item, because the cards show that. No card shows a
 * search, so a search is always answered
 */
export function unshownResult(run: Run | null, isSearch: boolean): EndedRun | null {
  if (run === null || run.kind === "underWay") return null;
  return run.kind === "done" && !isSearch ? null : run;
}
