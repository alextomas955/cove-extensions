import { useQuery } from "@tanstack/react-query";
import { ApiError, errorText } from "@cove-extensions/ui-shared/extensionRequest";

import type { RenamerOptions } from "../options";
import type { ScanEnqueued, ScanSummaryView } from "../../wire";
import { renamerGetScanResultOptions, renamerScanLibrary } from "../../wire";
import { followJobOptions } from "../followJob";
import { jobEnding, secondsLeft, type JobReading } from "../jobFollowLogic";
import { formatEta, isFinalizing, progressPercent } from "./dryRunLogic";

// The server keeps only the latest scan's result, so this one answers 404 after another scan
// finishes.
const SUPERSEDED =
  "Another library scan finished after this one, so its results replaced yours. Run the dry run again.";

export interface ScanDisplay {
  percent: number;
  finalizing: boolean;
  line: string;
  eta: string | null;
}

interface LibraryScan {
  summary: ScanSummaryView | null;
  /** Final: no summary is coming. */
  error: string | null;
  /** Null before the first read. */
  progress: ScanDisplay | null;
}

function scanDisplay(reading: JobReading): ScanDisplay {
  const { job, furthest } = reading;
  const percent = progressPercent(furthest);
  const finalizing = job.status === "completed" || isFinalizing(job.progress);
  return {
    percent,
    finalizing,
    eta: formatEta(secondsLeft(reading)),
    line: finalizing ? "Finalizing…" : (job.subTask ?? `Scanning your library… ${percent}%`),
  };
}

/** @param options must not change while the dialog is open */
export function useLibraryScan(options: RenamerOptions): LibraryScan {
  // A query and not a mutation, so that a second mount of one dialog joins the scan it started.
  // Static, because Cove invalidates queries each time a job finishes, and that would start another
  // scan. Dropped on close, so the next dialog scans again.
  const start = useQuery({
    queryKey: ["renamer", "scan-library", options],
    queryFn: async (): Promise<ScanEnqueued> =>
      (await renamerScanLibrary({ body: { options }, throwOnError: true })).data,
    staleTime: "static",
    gcTime: 0,
    retry: false,
  });

  const job = useQuery(followJobOptions(start.data?.jobId ?? null));
  const ending = jobEnding(job);
  const result = useQuery({
    ...renamerGetScanResultOptions({ path: { runId: start.data?.runId ?? "" } }),
    enabled: ending?.kind === "completed",
    staleTime: "static",
    retry: false,
  });

  function error(): string | null {
    if (start.isError) return errorText(start.error);
    if (ending !== null && ending.kind !== "completed") return ending.detail;
    if (!result.isError) return null;
    return result.error instanceof ApiError && result.error.status === 404
      ? SUPERSEDED
      : errorText(result.error);
  }

  return {
    summary: result.data ?? null,
    error: error(),
    progress: job.data === undefined ? null : scanDisplay(job.data),
  };
}
