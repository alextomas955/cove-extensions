// The e2e specs load this module under Node, which resolves only an explicit extension.
export const REMOVE_DOWNLOAD = "Remove download";

/** For a control repeated for each scene. */
export function removeDownloadOf(title: string): string {
  return `Remove the download of ${title}`;
}

export const REMOVAL_QUESTION =
  "Whisparr deletes the running downloads of this scene with all their files, also downloads you added yourself. If one of these files is a video in Cove, it is deleted too. Whisparr also stops monitoring the scene. Otherwise it can download it again.";

const NOT_MONITORED = "The scene is not monitored.";

export const DOWNLOAD_REMOVED = `Download removed. ${NOT_MONITORED}`;

export const NO_RUNNING_DOWNLOAD = `No running download any more. ${NOT_MONITORED}`;

export const DOWNLOAD_GOES_ON = `${NOT_MONITORED} The download goes on, because Whisparr could not remove it. Try again.`;

/** Where Whisparr did not answer, or no download is left to remove, so the download can be gone. */
export const REMOVAL_NOT_CONFIRMED = `${NOT_MONITORED} Cove could not confirm that the download was removed. To check, open Whisparr's Activity → Queue.`;
