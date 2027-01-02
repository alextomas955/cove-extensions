export const IMPORT_THESE_FILES = "Cove did not import these files";

/** For a list that names no file. */
export const IMPORT_SOME_FILES = "Cove did not import some files";

export const IMPORT_FIX_THEN_TRY_AGAIN =
  "Fix the reason, then select Try again. Nothing is downloaded.";

/** Also clears the count of the files not listed. Nothing is imported. */
export const IMPORT_DISMISS = "Dismiss all files";

export const IMPORT_IS_BEING_CLEARED = "Cove is clearing the list.";

export const IMPORT_DISMISS_CONFIRM = "Cove stops listing these files. No file is deleted.";

export const IMPORT_TRYING_AGAIN = "Trying again";

export const IMPORT_IMPORTED = "Imported";

export const IMPORT_TRIED_AGAIN_REFUSED = "Cove tried again and could not import this file.";

export const IMPORT_TRIED_AGAIN_HELD =
  "Cove needs a metadata server to import this file. Add one in Settings → Data Sources & Data → Metadata Servers.";

export const IMPORT_CANNOT_TRY_AGAIN = "Cove cannot try this file again.";

/** What the user does about the files of a card, in the order the cards stand. */
export const IMPORT_CARDS = {
  whisparr: {
    heading: "Check that Whisparr is running",
    nextStep: "Cove could not read Whisparr's root folders.",
  },
  libraryPaths: {
    heading: "Check the library paths in Cove",
    nextStep:
      "The folder must be in exactly one library path. Change that in Settings → Library → Paths & Storage.",
  },
  rootFolders: {
    heading: "Check the root folders in Whisparr",
    nextStep:
      "The folder must be in a root folder. Change that in Whisparr's Settings → Media Management.",
  },
  mergeVideos: {
    heading: "Merge the videos",
    nextStep:
      "Cove has more than one video for this scene or file. If they are the same, select them on the Videos page, then select Merge.",
  },
  sceneId: {
    heading: "Add the scene's ID",
    nextStep: `Cove does not know which scene this is. Add the ID to the scene's video, under "Remote IDs" on its Edit tab.`,
  },
  tryAgain: {
    heading: "Try again, then scan the library",
    nextStep:
      "If Try again fails, make sure that the file is in a library path. Then start a scan in Settings → Operations → Scan & Generate.",
  },
  // Clean changes nothing on the disk, and a scan that is not forced skips a folder that did not change.
  cleanThenScan: {
    heading: "Run Clean, then scan the folder",
    nextStep:
      'Cove has an entry for this file, but no video. Connect all drives first, because Clean also removes videos whose files it does not find. Run Clean in Settings → Operations → Maintenance. Then scan only the file\'s folder in Settings → Operations → Scan & Generate, with "Force rescan (ignore mtime)" on.',
  },
};

/** In place of the `whisparr` card's heading, where a try cannot reach Whisparr. */
export const IMPORT_CONNECT_WHISPARR = "Connect Whisparr";

export const IMPORT_UPDATE_WHISPARR = "Update Whisparr to the latest version";

export const IMPORT_COPY_API_KEY = "Copy the API key from Whisparr";

export const IMPORT_SCAN_TITLE = "Scan the library";

const SCAN_ADDS_FILES =
  "A scan in Settings → Operations → Scan & Generate adds files that are in a library path and that Cove does not have yet.";

export function importFilesNotListed(besideAList: boolean): string {
  return besideAList
    ? `More files are not listed here. ${SCAN_ADDS_FILES}`
    : `These files are not listed here. ${SCAN_ADDS_FILES} After the scan, select ${IMPORT_DISMISS}.`;
}

export function fileNameIn(path: string): string {
  return path.split(/[\\/]/).at(-1) ?? path;
}

export function importNoLongerListed(path: string): string {
  return `Cove did not try ${fileNameIn(path)} again. It is no longer listed here.`;
}
