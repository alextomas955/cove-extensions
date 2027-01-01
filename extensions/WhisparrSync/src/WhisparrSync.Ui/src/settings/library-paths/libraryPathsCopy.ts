// The e2e specs load this module under Node, which resolves only an explicit extension.
import { thenCheckAgain } from "../settingsCopy.ts";

export const FOLDER_AGREEMENT_TITLE = "Library paths that need a path in Whisparr";

export const FOLDER_AGREEMENT_READING = "Cove is reading the library paths.";

export const FOLDER_AGREEMENT_UNREADABLE = "Cove could not read the library paths.";

export const LIBRARY_PATHS_SHOW = "Show";

export const LIBRARY_PATHS_HIDE = "Hide";

export const LIBRARY_PATHS_LEAD =
  "The same folder can have a different path in Cove and in Whisparr. Changing a path here moves no files.";

export const LIBRARY_PATHS_IN_COVE = "Path in Cove";

/** Shown where the page is too narrow for columns. */
export const LIBRARY_PATHS_COVE = "Cove";

export const LIBRARY_PATHS_WHISPARR = "Whisparr";

export const LIBRARY_PATHS_SET_BY_YOU = "Set by you";

export const LIBRARY_PATHS_NO_LONGER_IN_COVE = "No longer a Cove library path";

export const LIBRARY_PATHS_NOT_FOUND = "Not found, no path needed";

export const LIBRARY_PATHS_NO_VIDEO = "No scanned video, no path needed";

const LIBRARY_PATHS_NOT_ON_DISK = "Cove does not find its newest videos on disk";

export function libraryPathNotRead(checkAgainOffered: boolean): string {
  return thenCheckAgain("Cove could not read this path.", checkAgainOffered);
}

export const LIBRARY_PATHS_ONLY_IF_USED = "Set a path only if Whisparr uses this folder.";

export const LIBRARY_PATHS_NONE_IN_COVE =
  "Cove has no library path. Add one in Settings → Library → Paths & Storage.";

export const LIBRARY_PATHS_NONE_FOUND = "None found in Whisparr. Finish the setup above.";

export function libraryPathsNeedAPath(count: number): string {
  return count === 1 ? "1 needs a path" : `${String(count)} need a path`;
}

export function libraryPathsNeedAVideo(count: number): string {
  return count === 1 ? "1 needs a scanned video" : `${String(count)} need a scanned video`;
}

export function libraryPathsNotRead(
  count: number,
  total: number,
  checkAgainOffered: boolean,
): string {
  if (total === 1) return libraryPathNotRead(checkAgainOffered);
  return thenCheckAgain(
    `Cove could not read ${String(count)} of ${String(total)} paths.`,
    checkAgainOffered,
  );
}

/** @param count at least one */
export function libraryPathsNotOnDisk(count: number, total: number): string {
  return total === 1
    ? LIBRARY_PATHS_NOT_ON_DISK
    : `Cove does not find the newest videos of ${String(count)} of ${String(total)} library paths on disk.`;
}

/** @param found at least one */
export function libraryPathsFound(found: number, total: number): string {
  if (found === total) return total === 1 ? "Found in Whisparr" : "All found in Whisparr";
  const others = total - found === 1 ? "The other needs no path." : "The others need no path.";
  return `${String(found)} of ${String(total)} found in Whisparr. ${others}`;
}

export const FOLDER_AGREEMENT_PATH = "Path in Whisparr";

export const FOLDER_AGREEMENT_PATH_PLACEHOLDER = "For example /videos";

export const FOLDER_AGREEMENT_NO_PATH = "Enter a path first.";

export const FOLDER_AGREEMENT_SAME_PATH = "The path is not changed.";

export const FOLDER_AGREEMENT_SAVE = "Save";

export const FOLDER_AGREEMENT_WITHDRAW = "Remove this path";

export const FOLDER_AGREEMENT_AFTER_WITHDRAW = "Cove then looks for the path itself.";

export const FOLDER_AGREEMENT_SAVE_IS_RUNNING = "Cove is checking this path with Whisparr.";

export const FOLDER_AGREEMENT_NEEDS_A_PATH = "Needs a path";

export const FOLDER_AGREEMENT_NEEDS_A_VIDEO = "Needs a scanned video";

/** No path Cove tried held a file of the size the library has. */
export const FOLDER_NOTHING_RESOLVED =
  "Cove did not find this folder in Whisparr. Enter its path so that Cove can link these files.";

export const FOLDER_MORE_THAN_ONE_RESOLVED =
  "Cove found this folder at more than one path in Whisparr. Enter the right one.";

export function folderNeedsAVideo(checkAgainOffered: boolean): string {
  const add = "Add one video to this folder and scan the library.";
  return checkAgainOffered ? `${add} Then select Check again above.` : add;
}

export function folderHasNoVideoOnDisk(checkAgainOffered: boolean): string {
  return thenCheckAgain(
    "Cove does not find this folder's newest videos on disk, so it cannot check the path. Connect the folder's drive. If the videos are gone, add one video to the folder and scan the library.",
    checkAgainOffered,
  );
}

export const FOLDER_UNDER_NO_LIBRARY_ROOT =
  "This folder is not in a Cove library path. Add it in Settings → Library → Paths & Storage, or remove it from Whisparr's root folders.";

export const FOLDER_SAVE_STORED =
  "Path saved. To use it for scenes already in Whisparr, run Library sync below.";

export const FOLDER_SAVE_REMOVED = "Path removed.";

export const FOLDER_SAVE_NOT_A_LIBRARY_ROOT =
  "That folder is not a Cove library path. Nothing was saved.";

export const FOLDER_SAVE_NOT_CONFIGURED =
  "Whisparr is not connected. Cove could not check the path.";

export function folderNotAtPath(path: string): string {
  return `Whisparr does not have this folder's files at ${path}. Check the path and save again. If Whisparr has only a folder inside it, add that folder as a library path in Cove and scan one video in it.`;
}

export function folderAgreementTriedSummary(count: number): string {
  return `Paths Cove tried (${String(count)})`;
}

/** An accessible name. The row itself shows the path alone. */
export function libraryPathName(root: string): string {
  return `Library path ${root}`;
}
