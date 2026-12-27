/** The sentences of the card of files Cove did not import. */
import type { ImportRefusalCause } from "../../wire";

export const IMPORT_THESE_FILES = "Cove did not import these files from Whisparr";

/** Heads the card when it lists no file by name. */
export const IMPORT_SOME_FILES = "Cove did not import some files from Whisparr";

export const IMPORT_FIX_THEN_TRY_AGAIN =
  "Fix the reason, then select Try again. Nothing is downloaded.";

/** Clears every listed file and the count of the files not listed. Nothing is imported. */
export const IMPORT_DISMISS = "Dismiss all";

export const IMPORT_IS_BEING_CLEARED = "Cove is clearing the list.";

export const IMPORT_DISMISS_CONFIRM = "Cove stops listing these files. No file is deleted.";

export const IMPORT_TRYING_AGAIN = "Trying again";

/** The import ran again for this file and refused it again. Its group's heading says why. */
export const IMPORT_TRIED_AGAIN_REFUSED = "Cove tried again and could not import this file.";

/** The import ran again and was held: Cove has no metadata server for Whisparr's source. */
export const IMPORT_TRIED_AGAIN_HELD =
  "Cove needs a metadata server to import this file. Add one in Settings → Data Sources & Data → Metadata Servers.";

export const IMPORT_CANNOT_TRY_AGAIN = "Cove cannot try this file again.";

export const IMPORT_NOT_CHECKED = "Cove could not check for files it did not import";

/** Why Cove refused a file, as the card groups the files. */
export interface ImportReason {
  readonly heading: string;
  /** What the person does about it, naming a place as `PlaceSentence` reads one. */
  readonly nextStep: string;
}

const NO_SCENE_FOUND = "Cove could not tell which scene the file belongs to";

/**
 * In the order the card draws them. Total by type, so a cause added to the wire enum fails the build
 * instead of listing its files nowhere.
 */
export const IMPORT_REASONS: Record<ImportRefusalCause | "noSceneId", ImportReason> = {
  notFoundUnderAnyRoot: {
    heading: "Not found in a library path",
    nextStep: "Add the folder as a library path in Settings → Library → Paths & Storage.",
  },
  ambiguousCandidates: {
    heading: "Found in more than one library path",
    nextStep: "Keep one copy, or remove the extra path in Settings → Library → Paths & Storage.",
  },
  unreadable: {
    heading: "Cove's own import failed",
    nextStep: "The reason is in Settings → System Info → Logs.",
  },
  notPlacedInLibrary: {
    heading: "Cove could not put the file in your library",
    nextStep:
      "It is still where Whisparr put it. Copy it into a library path, then run a library scan.",
  },
  outsideWhisparrRootFolders: {
    heading: "Outside Whisparr's root folders",
    nextStep: "Add the folder as a root folder in Whisparr's Settings → Media Management.",
  },
  noWhisparrRootFolders: {
    heading: "Whisparr gave Cove no root folder",
    nextStep: "Check that there is one in Whisparr's Settings → Media Management.",
  },
  whisparrRootFoldersNotRead: {
    heading: "Cove could not read Whisparr's root folders",
    nextStep: "Check that Whisparr is running.",
  },
  noLibraryFolders: {
    heading: "Cove had no library path",
    nextStep: "Add one in Settings → Library → Paths & Storage.",
  },
  ambiguousIdentity: {
    heading: "More than one video has the scene's ID",
    nextStep: "Select those videos on the Videos page, then select Merge.",
  },
  heldWithoutScene: {
    heading: NO_SCENE_FOUND,
    nextStep: `Add the scene's ID to the scene's video, under "Remote IDs" on its Edit tab.`,
  },
  // Try again reads the scene from what Whisparr sent, so an ID added to a video changes nothing.
  noSceneId: {
    heading: NO_SCENE_FOUND,
    nextStep: "Whisparr did not send an ID for the scene.",
  },
  heldByAnotherVideo: {
    heading: "Cove has the file on a different video",
    nextStep:
      "If both videos are the same scene, select them on the Videos page, then select Merge.",
  },
};

function fileNameIn(path: string): string {
  return path.split(/[\\/]/).at(-1) ?? path;
}

/** @param path the file Try again brought into the library, as Whisparr spells it */
export function importedFile(path: string): string {
  return `${fileNameIn(path)} is in your Cove library.`;
}

/** @param path the file Try again was pressed for after the list lost it, as Whisparr spells it */
export function importNoLongerListed(path: string): string {
  return `Cove did not try ${fileNameIn(path)} again. It is no longer listed here.`;
}

/** @param besideAList whether the card also lists files by name */
export function importFilesNotListed(besideAList: boolean): string {
  return `${besideAList ? "More" : "These"} files are not listed here. A scan in Settings → Operations → Scan & Generate adds files that are in a library path and that Cove does not have yet.`;
}
