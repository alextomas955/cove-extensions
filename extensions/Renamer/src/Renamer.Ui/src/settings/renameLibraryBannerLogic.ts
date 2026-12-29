import type { LibraryRenameSummaryView } from "../wire";
import { KIND_LABELS } from "./options";

export interface RenameLibraryBanner {
  kind: "success" | "warning" | "error";
  text: string;
  /** True also when the run has ended and it is not known whether it renamed files. */
  offersUndo: boolean;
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
      text: "Rename finished. Couldn't read how many files were renamed; check the undo line and run a dry run to see what's left.",
      offersUndo: true,
    };
  }

  const { renamed, skipped, failed, stoppedForSpace } = summary;
  const extras = [
    ...(skipped > 0 ? [`${skipped} skipped`] : []),
    ...(failed > 0 ? [`${failed} failed`] : []),
  ];
  const offersUndo = renamed > 0;
  const counts =
    [`${files(renamed)} renamed`, ...extras].join(", ") +
    (failed > 0 ? ". Cove's log names the failed files." : ".");

  if (stoppedForSpace.length > 0) {
    const kinds = stoppedForSpace.map((k) => KIND_LABELS[k]).join(", ");
    return {
      kind: "error",
      text:
        `Rename stopped early: not enough free space for ${kinds}. ${counts}` +
        (offersUndo ? " Files renamed before the stop stay renamed." : ""),
      offersUndo,
    };
  }

  if (renamed === 0 && extras.length === 0) {
    return { kind: "success", text: "Rename finished. Nothing needed renaming.", offersUndo };
  }

  return {
    kind: failed > 0 ? "error" : "success",
    text: `Rename finished. ${counts}`,
    offersUndo,
  };
}

/**
 * `mayHaveRun` is false only for a refusal. A job that failed or was cancelled may have renamed
 * files.
 */
export function buildRenameLibraryError(detail: string, mayHaveRun: boolean): string {
  return mayHaveRun
    ? `The rename stopped before it finished: ${detail}. Some files may already be renamed; check the undo line and run a dry run before you try again.`
    : `Couldn't rename: ${detail}. Nothing was changed; you can try again.`;
}

/** Never says that nothing changed: the job may have renamed files before it went quiet. */
export function buildRenameLibraryUnconfirmed(detail: string): string {
  return `Couldn't confirm the rename: ${detail}.`;
}
