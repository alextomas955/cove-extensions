/** What a background run reports once it ends, on the page that started it and over a selection. */
import { whisparrSyncGetJobStatus, type BulkJobStatus, type LibraryCardKind } from "../../wire";
import { RUN_DID_NOT_FINISH, RUN_FINISHED } from "../ui/copy";
import { stateOverSelection } from "../ui/selectionChoice";
import { announceWhenRunEnds } from "./cardsChanged";

/** An ended run's own line, and whether it reports a problem. */
export interface RunReport {
  readonly tone: "problem" | "info";
  readonly line: string;
}

/**
 * What an ended run says, or null for a run that has not ended.
 *
 * @param noReasonGiven what to say of a run that stopped early and reported neither a summary nor
 * an error
 */
export function endedRunReport(
  run: BulkJobStatus | undefined,
  noReasonGiven: string = RUN_DID_NOT_FINISH,
): RunReport | null {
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
    case "cancelled":
      return { tone: "problem", line: run.summary ?? run.error ?? noReasonGiven };
  }
}

/**
 * Repaints the selection's cards when the run ends, then states its result over them where an item
 * failed or was skipped, or the run stopped.
 *
 * It is stated there because the host's Jobs button is gone by the time a short run ends. The cards
 * say which item, so the line names none. Nothing is said once the reader has moved to another page,
 * where those cards are not on screen.
 *
 * @param title the action and the selection it covered, which heads the result
 */
export async function reportWhenRunEnds(
  title: string,
  kind: LibraryCardKind,
  coveIds: readonly number[],
  jobId: string,
): Promise<void> {
  const page = window.location.href;
  await announceWhenRunEnds(kind, coveIds, jobId);

  let status: BulkJobStatus;
  try {
    ({ data: status } = await whisparrSyncGetJobStatus({ path: { jobId }, throwOnError: true }));
  } catch {
    // A failed read says nothing rather than a guess. The run is still in Settings → Operations → Jobs.
    return;
  }

  const report = endedRunReport(status);
  if (report === null || window.location.href !== page) return;
  if (report.tone === "problem" || (status.entitiesPassedOver ?? 0) > 0) {
    await stateOverSelection(coveIds.length, report.tone, { title, body: report.line });
  }
}
