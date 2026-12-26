import type {
  FolderAgreementRefusal,
  FolderAgreementRootLine,
  FolderMappingSaveRequest,
  FolderMappingSaveResult,
} from "../wire";
import type { Press } from "../common/lib/pressLogic";
import { INSTANCE_OFFERS_NO_ROOT_FOLDER } from "../common/ui/copy";
import type { StatusOutcome } from "../common/ui/OutcomeLine";
import { hasFailed } from "./changeFailureLogic";
import {
  folderAgreementTriedSentence,
  FOLDER_AGREEMENT_NO_PATH,
  FOLDER_AGREEMENT_SAME_PATH,
  FOLDER_MORE_THAN_ONE_RESOLVED,
  FOLDER_NOTHING_RESOLVED,
  FOLDER_PROBE_COULD_NOT_BE_READ,
  FOLDER_SAVE_DID_NOT_REACH,
  FOLDER_SAVE_NOT_A_LIBRARY_ROOT,
  FOLDER_SAVE_NOT_CONFIGURED,
  FOLDER_SAVE_REMOVED,
  FOLDER_SAVE_STORED,
  FOLDER_UNDER_NO_LIBRARY_ROOT,
  folderNeedsAVideo,
  folderNotAtPath,
  LIBRARY_PATHS_NO_VIDEO,
  LIBRARY_PATHS_NONE_FOUND,
  LIBRARY_PATHS_NONE_IN_COVE,
  LIBRARY_PATHS_NOT_FOUND,
  libraryPathNotRead,
  libraryPathsFound,
  libraryPathsNotRead,
} from "./settingsCopy";

// The wire type admits null for a folder whose stated path is working.
type FolderRefusal = NonNullable<FolderAgreementRefusal>;

/** A save of the path of one folder. A blank path takes the one in force off the folder. */
export type FolderPress = Press<
  { readonly body: FolderMappingSaveRequest },
  FolderMappingSaveResult
>;

// Keyed by the wire enum, so a refusal added to it fails this build until it gets a sentence.
const REFUSAL_SENTENCES: Record<Exclude<FolderRefusal, "noFileToProbeWith">, string> = {
  instanceDeclaresNoRoot: INSTANCE_OFFERS_NO_ROOT_FOLDER,
  nothingResolved: FOLDER_NOTHING_RESOLVED,
  moreThanOneResolved: FOLDER_MORE_THAN_ONE_RESOLVED,
  probeCouldNotBeRead: FOLDER_PROBE_COULD_NOT_BE_READ,
  folderUnderNoLibraryRoot: FOLDER_UNDER_NO_LIBRARY_ROOT,
};

function refusalSentence(refusal: FolderRefusal, checkAgainOffered: boolean): string {
  return refusal === "noFileToProbeWith"
    ? folderNeedsAVideo(checkAgainOffered)
    : REFUSAL_SENTENCES[refusal];
}

/** A state a reader has to do something about. */
export type FolderNeed = "needsPath" | "needsScannedVideo";

/** What the reader has to do for the folder, or null where that is nothing. */
export function needOf({ state }: FolderAgreementRootLine): FolderNeed | null {
  return state === "needsPath" || state === "needsScannedVideo" ? state : null;
}

/** The path Cove uses for the folder in Whisparr: the one a reader stated, else the one it found. */
export function pathInForce({ mapping, instancePath }: FolderAgreementRootLine): string | null {
  return mapping ?? instancePath;
}

/** What stands in the place of a path while there is none and none is asked for. */
export function wordsForNoPath(
  { state }: FolderAgreementRootLine,
  checkAgainOffered: boolean,
): string | null {
  switch (state) {
    case "notFoundInWhisparr":
      return LIBRARY_PATHS_NOT_FOUND;
    case "noScannedVideo":
      return LIBRARY_PATHS_NO_VIDEO;
    case "notRead":
      return libraryPathNotRead(checkAgainOffered);
    default:
      return null;
  }
}

/**
 * Whether a press opens the path field. A folder that needs a path has the field open already. No
 * typed path can be checked while Cove holds no video in the folder, or while Whisparr does not
 * answer about a folder that has no path.
 */
export function opensItsField(line: FolderAgreementRootLine): boolean {
  switch (line.state) {
    case "found":
    case "notFoundInWhisparr":
      return true;
    case "notRead":
      return line.mapping !== null;
    default:
      return false;
  }
}

/** Why the folder needs something. */
export function reasonFor(
  { refusal, mapping }: FolderAgreementRootLine,
  checkAgainOffered: boolean,
): string | null {
  if (refusal === null) return null;
  return mapping !== null && refusal === "nothingResolved"
    ? folderNotAtPath(mapping)
    : refusalSentence(refusal, checkAgainOffered);
}

/**
 * Why `path` cannot be saved for the folder, or null where it can. The path in force can be saved
 * again only while it does not work, for a reader who has put it right in Whisparr.
 */
export function pathSaveRefusal(line: FolderAgreementRootLine, path: string): string | null {
  if (path.trim() === "") return FOLDER_AGREEMENT_NO_PATH;
  return line.state !== "needsPath" && path.trim() === pathInForce(line)
    ? FOLDER_AGREEMENT_SAME_PATH
    : null;
}

/** What the closed Library paths row says: what needs something, or one sentence about them all. */
export type LibraryPathsSummary =
  | { readonly kind: "needs"; readonly paths: number; readonly videos: number }
  | { readonly kind: "states"; readonly sentence: string };

/** The summary of `lines`. A folder that is no longer a library path does not count. */
export function summaryOf(
  lines: readonly FolderAgreementRootLine[],
  checkAgainOffered: boolean,
): LibraryPathsSummary {
  const held = lines.filter(({ state }) => state !== "noLongerALibraryPath");
  const count = (state: FolderAgreementRootLine["state"]) =>
    held.filter((line) => line.state === state).length;
  const says = (sentence: string) => ({ kind: "states", sentence }) as const;

  const paths = count("needsPath");
  const videos = count("needsScannedVideo");
  if (paths + videos > 0) return { kind: "needs", paths, videos };

  const notRead = count("notRead");
  if (notRead > 0) return says(libraryPathsNotRead(notRead, held.length, checkAgainOffered));
  if (held.length === 0) return says(LIBRARY_PATHS_NONE_IN_COVE);

  const found = count("found");
  return says(found === 0 ? LIBRARY_PATHS_NONE_FOUND : libraryPathsFound(found, held.length));
}

/** What a save came to, or null before it ends. */
export function folderSaveOutcome(
  press: FolderPress,
  checkAgainOffered: boolean,
): StatusOutcome | null {
  if (hasFailed(press)) return { kind: "error", sentence: FOLDER_SAVE_DID_NOT_REACH };
  if (press.kind !== "answered") return null;

  const { outcome, refusal, tried } = press.answer;
  switch (outcome) {
    case "stored":
      return { kind: "success", sentence: FOLDER_SAVE_STORED };
    case "removed":
      return { kind: "success", sentence: FOLDER_SAVE_REMOVED };
    case "notALibraryRoot":
      return { kind: "error", sentence: FOLDER_SAVE_NOT_A_LIBRARY_ROOT };
    case "notConfigured":
      return { kind: "error", sentence: FOLDER_SAVE_NOT_CONFIGURED };
    case "refused": {
      // The server names a reason on every refusal. The wire type holds it nullable because the
      // settled outcomes carry none.
      if (refusal === null) {
        return { kind: "error", sentence: folderAgreementTriedSentence(tried) };
      }
      const sentence =
        refusal === "nothingResolved"
          ? folderNotAtPath(press.sent.body.instancePath)
          : refusalSentence(refusal, checkAgainOffered);
      return { kind: "error", sentence };
    }
  }
}

/** Whether the save took a set path off its folder. */
export function pathRemoved(press: FolderPress | undefined): boolean {
  return press?.kind === "answered" && press.answer.outcome === "removed";
}

/** Whether the save settled the folder, so the folders are worth reading again. */
export function saveSettled(press: FolderPress | undefined): boolean {
  return pathRemoved(press) || (press?.kind === "answered" && press.answer.outcome === "stored");
}
