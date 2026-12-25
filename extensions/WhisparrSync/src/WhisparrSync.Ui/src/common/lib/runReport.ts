/**
 * What a selection-bar run reports once it ends.
 *
 * A run that left part of the selection unchanged says so over the cards, because the host's Jobs
 * button is gone by the time a short run ends. The cards say which item, so the line names none.
 * Nothing is said once the reader has moved to another page, where those cards are not on screen.
 */
import { whisparrSyncGetJobStatus, type BulkJobStatus, type LibraryCardKind } from "../../wire";
import { RUN_DID_NOT_FINISH, RUN_FINISHED } from "../ui/copy";
import { chooseForSelection } from "../ui/selectionChoice";
import { announceWhenRunEnds } from "./cardsChanged";

/**
 * Repaints the selection's cards when the run ends, then states its result where an item failed or
 * the run stopped, and for a studio or performer run where an item was skipped.
 */
export async function reportWhenRunEnds(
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

  const line = partialRunLine(kind, status);
  if (line !== null && window.location.href === page) {
    await chooseForSelection([], coveIds.length, line);
  }
}

// The job's own summary where any item failed or was skipped, or the run stopped short. Null where
// every item took the change, or where the run has not stopped.
// A run the setup check stopped completes with no count at all, and its summary says why.
// A video run counts a scene already in the asked-for state as skipped, and the count cannot tell
// it from a scene Cove did not send. So a video run reports only a failure or a stop.
function partialRunLine(kind: LibraryCardKind, status: BulkJobStatus): string | null {
  switch (status.status) {
    case "pending":
    case "running":
      return null;
    case "completed": {
      if ((status.entitiesTotal ?? 0) === 0) {
        return status.summary ?? RUN_FINISHED;
      }
      const passedOver = kind === "video" ? 0 : (status.entitiesPassedOver ?? 0);
      return (status.entitiesRefused ?? 0) + passedOver === 0
        ? null
        : (status.summary ?? RUN_FINISHED);
    }
    case "failed":
    case "cancelled":
      return status.summary ?? RUN_DID_NOT_FINISH;
  }
}
