// The e2e specs load this module under Node, which resolves only an explicit extension.
export const REMOVE_DOWNLOAD = "Remove download";

/** For a control repeated for each scene. */
export function removeDownloadOf(title: string): string {
  return `Remove the download of ${title}`;
}

export const REMOVAL_QUESTION =
  "Whisparr deletes the running downloads of this scene and all their files, including downloads you added yourself. If one of these files is a video in Cove, it is deleted too.\n\nWhisparr also stops monitoring the scene, so it does not download it again by itself.";

const NOT_MONITORED = "The scene is not monitored.";

export const DOWNLOAD_REMOVED = `Download removed. ${NOT_MONITORED}`;

export const NO_RUNNING_DOWNLOAD = `No download is running. ${NOT_MONITORED}`;

export const DOWNLOAD_GOES_ON = `Whisparr could not remove the download, so it is still running. Try again. ${NOT_MONITORED}`;

/** Where Whisparr did not answer, or no download is left to remove, so the download can be gone. */
export const REMOVAL_NOT_CONFIRMED = `Cove could not confirm that the download was removed. Check Whisparr's Activity → Queue. ${NOT_MONITORED}`;
