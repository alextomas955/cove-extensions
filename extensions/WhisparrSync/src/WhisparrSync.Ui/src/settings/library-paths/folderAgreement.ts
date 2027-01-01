import type {
  FolderAgreementRefusal,
  FolderAgreementRootLine,
  FolderMappingSaveRequest,
  FolderMappingSaveResult,
} from "../../wire";
import type { Press } from "../../common/lib/press";
import { INSTANCE_OFFERS_NO_ROOT_FOLDER } from "../../common/ui/copy";
import type { Outcome } from "../../common/ui/OutcomeLine";
import { hasFailed, requestFailure } from "../changeFailure";
import {
  FOLDER_AGREEMENT_NO_PATH,
  FOLDER_AGREEMENT_SAME_PATH,
  FOLDER_MORE_THAN_ONE_RESOLVED,
  FOLDER_NOTHING_RESOLVED,
  FOLDER_SAVE_NOT_A_LIBRARY_ROOT,
  FOLDER_SAVE_NOT_CONFIGURED,
  FOLDER_SAVE_REMOVED,
  FOLDER_SAVE_STORED,
  FOLDER_UNDER_NO_LIBRARY_ROOT,
  folderHasNoVideoOnDisk,
  folderNeedsAVideo,
  folderNotAtPath,
  LIBRARY_PATHS_NO_VIDEO,
  LIBRARY_PATHS_NONE_FOUND,
  LIBRARY_PATHS_NONE_IN_COVE,
  LIBRARY_PATHS_NOT_FOUND,
  libraryPathNotRead,
  libraryPathsFound,
  libraryPathsNotOnDisk,
  libraryPathsNotRead,
} from "./libraryPathsCopy";
import { FOLDER_PROBE_COULD_NOT_BE_READ } from "../settingsCopy";

// The wire type admits null for a folder whose path works.
type FolderRefusal = NonNullable<FolderAgreementRefusal>;

/** A blank path takes the one in force off the folder. */
export type FolderPress = Press<
  { readonly body: FolderMappingSaveRequest },
  FolderMappingSaveResult
>;

const REFUSAL_SENTENCES: Record<
  Exclude<FolderRefusal, "noFileToProbeWith" | "noFileOnDisk">,
  string
> = {
  instanceDeclaresNoRoot: INSTANCE_OFFERS_NO_ROOT_FOLDER,
  nothingResolved: FOLDER_NOTHING_RESOLVED,
  moreThanOneResolved: FOLDER_MORE_THAN_ONE_RESOLVED,
  probeCouldNotBeRead: FOLDER_PROBE_COULD_NOT_BE_READ,
  folderUnderNoLibraryRoot: FOLDER_UNDER_NO_LIBRARY_ROOT,
};

function refusalSentence(refusal: FolderRefusal, checkAgainOffered: boolean): string {
  switch (refusal) {
    case "noFileToProbeWith":
      return folderNeedsAVideo(checkAgainOffered);
    case "noFileOnDisk":
      return folderHasNoVideoOnDisk(checkAgainOffered);
    default:
      return REFUSAL_SENTENCES[refusal];
  }
}

export type FolderNeed = "needsPath" | "needsScannedVideo";

export function needOf({ state }: FolderAgreementRootLine): FolderNeed | null {
  return state === "needsPath" || state === "needsScannedVideo" ? state : null;
}

/** The path the user stated, else the one Cove found. */
export function pathInForce({ mapping, instancePath }: FolderAgreementRootLine): string | null {
  return mapping ?? instancePath;
}

/** For a folder that has no path and is asked for none. */
export function wordsForNoPath(
  { state }: FolderAgreementRootLine,
  checkAgainOffered: boolean,
): string | null {
  switch (state) {
    case "notFoundInWhisparr":
      return LIBRARY_PATHS_NOT_FOUND;
    case "noScannedVideo":
      return LIBRARY_PATHS_NO_VIDEO;
    case "notOnDisk":
      return folderHasNoVideoOnDisk(checkAgainOffered);
    case "notRead":
      return libraryPathNotRead(checkAgainOffered);
    default:
      return null;
  }
}

/**
 * A folder that needs a path has the field open already. No typed path can be checked while Cove
 * has no video in the folder or on disk, or while Whisparr does not answer about a folder that has no
 * path. A path stated before can still be removed.
 */
export function opensItsField(line: FolderAgreementRootLine): boolean {
  switch (line.state) {
    case "found":
    case "notFoundInWhisparr":
      return true;
    case "notOnDisk":
    case "notRead":
      return line.mapping !== null;
    default:
      return false;
  }
}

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
 * The path in force can be saved again only while it does not work, for a user who has put it right
 * in Whisparr.
 */
export function pathSaveRefusal(line: FolderAgreementRootLine, path: string): string | null {
  if (path.trim() === "") return FOLDER_AGREEMENT_NO_PATH;
  return line.state !== "needsPath" && path.trim() === pathInForce(line)
    ? FOLDER_AGREEMENT_SAME_PATH
    : null;
}

export type LibraryPathsSummary =
  | { readonly kind: "needs"; readonly paths: number; readonly videos: number }
  | { readonly kind: "states"; readonly sentence: string };

/** A folder that is no longer a library path does not count. */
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

  const notOnDisk = count("notOnDisk");
  if (notOnDisk > 0) return says(libraryPathsNotOnDisk(notOnDisk, held.length));

  const found = count("found");
  return says(found === 0 ? LIBRARY_PATHS_NONE_FOUND : libraryPathsFound(found, held.length));
}

export function folderSaveOutcome(press: FolderPress, checkAgainOffered: boolean): Outcome | null {
  if (hasFailed(press)) return { mark: "problem", sentence: requestFailure(press) };
  if (press.kind !== "answered") return null;

  const { outcome, refusal } = press.answer;
  switch (outcome) {
    case "stored":
      return { mark: "done", sentence: FOLDER_SAVE_STORED };
    case "removed":
      return { mark: "done", sentence: FOLDER_SAVE_REMOVED };
    case "notALibraryRoot":
      return { mark: "problem", sentence: FOLDER_SAVE_NOT_A_LIBRARY_ROOT };
    case "notConfigured":
      return { mark: "problem", sentence: FOLDER_SAVE_NOT_CONFIGURED };
    case "refused": {
      // The server names a reason on every refusal. The wire type is nullable for the settled
      // outcomes.
      const sentence =
        refusal === null || refusal === "nothingResolved"
          ? folderNotAtPath(press.sent.body.instancePath)
          : refusalSentence(refusal, checkAgainOffered);
      return { mark: "problem", sentence };
    }
  }
}

export function pathRemoved(press: FolderPress | undefined): boolean {
  return press?.kind === "answered" && press.answer.outcome === "removed";
}

/** Settled folders are worth reading again. */
export function saveSettled(press: FolderPress | undefined): boolean {
  return pathRemoved(press) || (press?.kind === "answered" && press.answer.outcome === "stored");
}
