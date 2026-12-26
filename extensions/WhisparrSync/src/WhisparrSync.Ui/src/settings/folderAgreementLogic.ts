import type {
  FolderAgreementRefusal,
  FolderAgreementRootLine,
  FolderMappingSaveResult,
} from "../wire";
import { INSTANCE_OFFERS_NO_ROOT_FOLDER } from "../common/ui/copy";
import {
  folderAgreementTriedSentence,
  FOLDER_AGREEMENT_NEEDS_A_PATH,
  FOLDER_AGREEMENT_NOTHING_TO_SETTLE,
  FOLDER_MORE_THAN_ONE_RESOLVED,
  FOLDER_NOTHING_RESOLVED,
  FOLDER_NO_FILE_TO_PROBE_WITH,
  FOLDER_PROBE_COULD_NOT_BE_READ,
  FOLDER_SAVE_DID_NOT_REACH,
  FOLDER_SAVE_NOT_A_LIBRARY_ROOT,
  FOLDER_SAVE_NOT_CONFIGURED,
  FOLDER_SAVE_REMOVED,
  FOLDER_SAVE_STORED,
  FOLDER_UNDER_NO_LIBRARY_ROOT,
  folderSaveNothingResolvedSentence,
} from "./settingsCopy";

// The wire type admits null for a folder whose stated path is working.
type FolderRefusal = NonNullable<FolderAgreementRefusal>;

export type FolderSaveAnswer =
  | { readonly kind: "answered"; readonly result: FolderMappingSaveResult }
  | { readonly kind: "didNotReach" };

// Keyed by the wire enum, so a refusal added to it fails this build until it gets a sentence.
const REFUSAL_SENTENCES: Record<FolderRefusal, string> = {
  instanceDeclaresNoRoot: INSTANCE_OFFERS_NO_ROOT_FOLDER,
  noFileToProbeWith: FOLDER_NO_FILE_TO_PROBE_WITH,
  nothingResolved: FOLDER_NOTHING_RESOLVED,
  moreThanOneResolved: FOLDER_MORE_THAN_ONE_RESOLVED,
  probeCouldNotBeRead: FOLDER_PROBE_COULD_NOT_BE_READ,
  folderUnderNoLibraryRoot: FOLDER_UNDER_NO_LIBRARY_ROOT,
};

/**
 * The folders the page has a row for: those with a stated path, and those a check or a run needs
 * something for. A folder Whisparr could not be asked about has nothing for the reader to correct,
 * so it shows its stated path alone.
 */
export function foldersWithARow(
  lines: readonly FolderAgreementRootLine[],
): FolderAgreementRootLine[] {
  return lines
    .filter(
      ({ mapping, state }) =>
        mapping !== null || state === "needsPath" || state === "needsScannedVideo",
    )
    .map((line) => (line.state === "notRead" ? { ...line, refusal: null, pathsTried: [] } : line));
}

// Refusals a stated path cannot settle. Cove holds no file under the folder, so no typed path
// would change anything.
const NOTHING_TO_STATE: ReadonlySet<FolderRefusal> = new Set(["noFileToProbeWith"]);

/**
 * Whether the path in force on `line` can only be withdrawn. A save re-runs the read that produced
 * the refusal, so every path a reader could type is refused again.
 */
export function withdrawsOnly(line: FolderAgreementRootLine): boolean {
  return line.mapping !== null && line.refusal !== null && NOTHING_TO_STATE.has(line.refusal);
}

/**
 * Whether the folder has a path field under it. The field also withdraws the path in force, because
 * a blank save is the withdrawal. Where no typed path could be stored, withdrawal gets its own
 * control instead.
 */
export function asksForAPath(line: FolderAgreementRootLine): boolean {
  if (line.mapping !== null) {
    return !withdrawsOnly(line);
  }
  return line.refusal === null || !NOTHING_TO_STATE.has(line.refusal);
}

/** What a folder's own row says about it at a glance. */
export type FolderAgreementState = "settled" | "needsAPath" | "nothingToSettle";

/**
 * Which of the three states `line` is in. A line carrying no refusal is settled whether Cove worked
 * its path out or a reader stated one, because neither leaves anything to do.
 */
export function stateOf(line: FolderAgreementRootLine): FolderAgreementState {
  if (line.refusal === null) {
    return "settled";
  }
  return NOTHING_TO_STATE.has(line.refusal) ? "nothingToSettle" : "needsAPath";
}

export const STATE_LABELS: Record<Exclude<FolderAgreementState, "settled">, string> = {
  needsAPath: FOLDER_AGREEMENT_NEEDS_A_PATH,
  nothingToSettle: FOLDER_AGREEMENT_NOTHING_TO_SETTLE,
};

/** Why the folder is not settled, or null where it is. */
export function reasonFor(line: FolderAgreementRootLine): string | null {
  return line.refusal === null ? null : REFUSAL_SENTENCES[line.refusal];
}

export function saveAnswerSentence(answer: FolderSaveAnswer): string {
  if (answer.kind === "didNotReach") {
    return FOLDER_SAVE_DID_NOT_REACH;
  }

  const { outcome, refusal, tried } = answer.result;
  switch (outcome) {
    case "stored":
      return FOLDER_SAVE_STORED;
    case "removed":
      return FOLDER_SAVE_REMOVED;
    case "notALibraryRoot":
      return FOLDER_SAVE_NOT_A_LIBRARY_ROOT;
    case "notConfigured":
      return FOLDER_SAVE_NOT_CONFIGURED;
    case "refused":
      // The server names a reason on every refusal. The wire type holds it nullable because the
      // settled outcomes carry none.
      if (refusal === null) return folderAgreementTriedSentence(tried);
      return refusal === "nothingResolved"
        ? folderSaveNothingResolvedSentence(tried)
        : REFUSAL_SENTENCES[refusal];
  }
}

/** Whether the save settled the folder, so the prompts are worth reading again. */
export function saveSettled(answer: FolderSaveAnswer): boolean {
  return (
    answer.kind === "answered" &&
    (answer.result.outcome === "stored" || answer.result.outcome === "removed")
  );
}
