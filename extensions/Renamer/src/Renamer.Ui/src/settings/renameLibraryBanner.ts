import type { LibraryRenameSummaryView } from "../wire";
import { KIND_LABELS } from "./options";

export interface RenameLibraryBanner {
  kind: "success" | "warning" | "error";
  text: string;
}

function files(n: number): string {
  return `${n === 0 ? "No" : n} file${n === 1 ? "" : "s"}`;
}

/**
 * Null means that the counts could not be read, so the run may have renamed files. A run with failed
 * files, or with a kind that ran out of disk space, reads as an error although the job completed.
 */
export function buildRenameLibraryResult(
  summary: LibraryRenameSummaryView | null,
): RenameLibraryBanner {
  if (summary === null) {
    return {
      kind: "warning",
      text: "Rename finished, but the number of renamed files couldn't be read. Do a dry run to see what's left.",
    };
  }

  const { renamed, skipped, failed, stoppedForSpace } = summary;
  const extras = [
    ...(skipped > 0 ? [`${skipped} skipped`] : []),
    ...(failed > 0 ? [`${failed} failed`] : []),
  ];
  const counts =
    [`${files(renamed)} renamed`, ...extras].join(", ") +
    (failed > 0 ? ". Cove's log says why." : ".");

  if (stoppedForSpace.length > 0) {
    const kinds = stoppedForSpace.map((k) => KIND_LABELS[k]).join(", ");
    return {
      kind: "error",
      text:
        `Rename stopped early: not enough free space for ${kinds}. ${counts}` +
        (renamed > 0 ? " Files renamed before the stop stay renamed." : ""),
    };
  }

  if (renamed === 0 && extras.length === 0) {
    return { kind: "success", text: "Rename finished. Nothing needed renaming." };
  }

  return {
    kind: failed > 0 ? "error" : "success",
    text: `Rename finished. ${counts}`,
  };
}

/** For a refusal, which renamed nothing. */
export function buildRenameLibraryRefused(detail: string): string {
  return `Couldn't rename: ${detail}. Nothing was changed; you can try again.`;
}

/** For a job that failed or was cancelled, which may have renamed files. */
export function buildRenameLibraryStopped(detail: string): string {
  return `The rename stopped early: ${detail}. Some files may already be renamed. Do a dry run before you try again.`;
}

/** For a job that the page cannot follow. It may have started, and may still be renaming files. */
export function buildRenameLibraryUnconfirmed(detail: string): string {
  return `Couldn't confirm the rename: ${detail}. It may still be running, so check your library before trying again.`;
}
