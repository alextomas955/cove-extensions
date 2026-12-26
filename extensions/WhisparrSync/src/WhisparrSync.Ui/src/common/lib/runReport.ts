/** What a background run reports, on the page that started it and over a selection. */
import type { UseQueryResult } from "@tanstack/react-query";

import type { BulkJobStatus } from "../../wire";
import {
  RUN_DID_NOT_FINISH,
  RUN_FINISHED,
  RUN_RESULT_NOT_READ,
  RUN_WAS_CANCELLED,
} from "../ui/copy";

/** A run's own line, and what kind of result it is. */
export interface RunReport {
  /**
   * Failed for a run that failed, problem for one that was cancelled, left an item undone or gave no
   * result, and info otherwise.
   */
  readonly tone: "failed" | "problem" | "info";
  readonly line: string;
}

/** A run whose status Cove no longer answers for. */
const RESULT_NOT_READ: RunReport = { tone: "problem", line: RUN_RESULT_NOT_READ };

/** What an ended run says, or null for a run that has not ended. */
export function endedRunReport(run: BulkJobStatus | undefined): RunReport | null {
  switch (run?.status) {
    case undefined:
    case "pending":
    case "running":
      return null;
    case "completed":
      return {
        tone: (run.entitiesRefused ?? 0) > 0 ? "problem" : "info",
        line: run.summary ?? RUN_FINISHED,
      };
    case "failed":
      return { tone: "failed", line: run.summary ?? run.error ?? RUN_DID_NOT_FINISH };
    case "cancelled":
      return { tone: "problem", line: run.summary ?? run.error ?? RUN_WAS_CANCELLED };
  }
}

/** A run a page follows: queued, still going, or ended with its report. */
export type FollowedRun =
  { readonly state: "pending" | "running" } | ({ readonly state: "ended" } & RunReport);

/** Where a followed run has got to, or null where none was started. */
export function followedRun(
  jobId: string | null,
  status: Pick<UseQueryResult<BulkJobStatus, unknown>, "data" | "isError">,
): FollowedRun | null {
  if (jobId === null) return null;
  if (status.isError) return { state: "ended", ...RESULT_NOT_READ };
  if (status.data?.status === "pending") return { state: "pending" };
  const report = endedRunReport(status.data);
  return report === null ? { state: "running" } : { state: "ended", ...report };
}

/**
 * What to say of a run over the cards on screen, or null for one that changed every item it was
 * given, because the cards show that. A search changes no card, and neither does a run that found no
 * item, so both are always answered.
 *
 * @param last the status the run stopped with, or null where Cove no longer answers for it
 */
export function reportOfRun(last: BulkJobStatus | null, isSearch: boolean): RunReport | null {
  if (last === null) return RESULT_NOT_READ;
  const report = endedRunReport(last);
  const changedAll = (last.entitiesApplied ?? 0) > 0 && (last.entitiesPassedOver ?? 0) === 0;
  return isSearch || report?.tone !== "info" || !changedAll ? report : null;
}
