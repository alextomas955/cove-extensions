/**
 * What a selection-bar run reports once it ends.
 *
 * A run that left part of the selection unchanged says so over the cards, because the host's Jobs
 * button is gone by the time a short run ends. The cards say which item, so the line names none.
 * Nothing is said once the reader has moved to another page, where those cards are not on screen.
 */
import { whisparrSyncGetJobStatus, type BulkJobStatus, type LibraryCardKind } from "../../wire";
import { RUN_DID_NOT_FINISH, RUN_FINISHED } from "../ui/copy";
import { stateOverSelection } from "../ui/selectionChoice";
import { announceWhenRunEnds } from "./cardsChanged";

/**
 * Repaints the selection's cards when the run ends, then states its result where an item failed or
 * was skipped, or the run stopped.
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

  const result = partialRunResult(status);
  if (result !== null && window.location.href === page) {
    await stateOverSelection(coveIds.length, result.tone, { title, body: result.line });
  }
}

// The job's own summary where any item failed or was skipped, or the run stopped short. Null where
// every item took the change, or where the run has not stopped.
// A run the setup check stopped completes with no count at all, and its summary says why.
function partialRunResult(
  status: BulkJobStatus,
): { readonly tone: "problem" | "info"; readonly line: string } | null {
  switch (status.status) {
    case "pending":
    case "running":
      return null;
    case "completed": {
      const line = status.summary ?? RUN_FINISHED;
      if ((status.entitiesTotal ?? 0) === 0 || (status.entitiesRefused ?? 0) > 0) {
        return { tone: "problem", line };
      }
      return (status.entitiesPassedOver ?? 0) > 0 ? { tone: "info", line } : null;
    }
    case "failed":
    case "cancelled":
      return { tone: "problem", line: status.summary ?? RUN_DID_NOT_FINISH };
  }
}
