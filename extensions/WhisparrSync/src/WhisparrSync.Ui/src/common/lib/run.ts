/** One background run, from its job's status to what a page says of it. */
import type { UseQueryResult } from "@tanstack/react-query";

import type { BulkJobStatus } from "../../wire";
import {
  PRESS_WAS_REFUSED,
  RUN_DID_NOT_FINISH,
  RUN_FINISHED,
  RUN_RESULT_NOT_READ,
  RUN_START_NOT_CONFIRMED,
  RUN_WAS_CANCELLED,
  RUN_WAS_NOT_STARTED,
} from "../ui/copy";
import type { FailedPress } from "./pressLogic";

/** What a press that starts a run says where no answer named a job. */
export function startFailure(press: FailedPress<unknown>): {
  readonly kind: "error" | "warning";
  readonly sentence: string;
} {
  if (press.kind === "refused") return { kind: "error", sentence: PRESS_WAS_REFUSED[press.by] };
  return press.notTaken === true
    ? { kind: "error", sentence: RUN_WAS_NOT_STARTED }
    : { kind: "warning", sentence: RUN_START_NOT_CONFIRMED };
}

/** A run that is over. Its line is the job's own, or ours where the job wrote none. */
export type EndedRun = { readonly line: string } & (
  | { readonly kind: "done" }
  /** It counted no item. Its line says why, or what it did that it does not count. */
  | { readonly kind: "nothingToDo" }
  /** It left an item undone: one that failed, or only ones it had nothing to do for. */
  | { readonly kind: "partly"; readonly failed: boolean }
  /** It failed or was cancelled, also where a setup check kept it from starting. */
  | { readonly kind: "stopped"; readonly cancelled: boolean }
  /** Cove no longer answers for it, and it can still run. */
  | { readonly kind: "unknown" }
);

export type Run = { readonly kind: "underWay"; readonly queued: boolean } | EndedRun;

/** @param status what Cove answers for the job, or null where it no longer answers for it */
export function runOf(status: BulkJobStatus | null): Run {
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
  {
    entitiesApplied,
    entitiesRefused,
    entitiesPassedOver,
  }: Pick<BulkJobStatus, "entitiesApplied" | "entitiesRefused" | "entitiesPassedOver">,
  line: string,
): EndedRun {
  const failed = (entitiesRefused ?? 0) > 0;
  if (failed || (entitiesPassedOver ?? 0) > 0) return { kind: "partly", failed, line };
  return { kind: (entitiesApplied ?? 0) > 0 ? "done" : "nothingToDo", line };
}

/** The run `jobId` as its followed status reads, or null where none was started. */
export function followedRun(
  jobId: string | null,
  { data, isError }: Pick<UseQueryResult<BulkJobStatus, unknown>, "data" | "isError">,
): Run | null {
  if (jobId === null) return null;
  if (isError) return runOf(null);
  return data === undefined ? { kind: "underWay", queued: false } : runOf(data);
}

/** How an ended run went wrong, or null where it did not. Red is for a run that failed alone. */
export function problemIn(run: EndedRun): "error" | "warning" | null {
  switch (run.kind) {
    case "done":
    case "nothingToDo":
      return null;
    case "partly":
      return run.failed ? "warning" : null;
    case "stopped":
      return run.cancelled ? "warning" : "error";
    case "unknown":
      return "warning";
  }
}

/**
 * What an ended run over the cards on screen has to say, or null for one that changed every item it
 * was given, because the cards show that. No card shows a search, so a search is always answered.
 */
export function unshownResult(run: Run | null, isSearch: boolean): EndedRun | null {
  if (run === null || run.kind === "underWay") return null;
  return run.kind === "done" && !isSearch ? null : run;
}
