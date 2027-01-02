import { groupThousands } from "../../common/ui/copy";
import type { StuckAfterReject } from "../../wire";

export const STUCK_TITLE = "Downloads that need a decision";

export const STUCK_IMPORT = "Import";

/** Drawn after the name of the button, as is the one of Reject. */
export const STUCK_IMPORT_WHEN = "only if the name fits the scene above it.";

export const STUCK_REJECT = "Reject";

export const STUCK_REJECT_WHEN = "if it is another scene.";

export const STUCK_REJECT_TITLE = "Reject download";

export const STUCK_DOWNLOAD = "Download";

export const STUCK_SCENE = "Scene";

export const STUCK_DATE = "Date";

export const STUCK_STUDIO = "Studio";

export const STUCK_PERFORMERS = "Performers";

export const STUCK_NO_SCENE = "Whisparr does not know the scene.";

export const WHISPARRS_QUEUE = "Whisparr's queue";

export const STUCK_IMPORTING = "Importing";

export const STUCK_CAN_TAKE_A_MINUTE = "Can take a minute";

export const STUCK_NO_ANSWER = "Whisparr does not answer";

export const STUCK_IMPORTED = "Imported";

export const STUCK_REJECTING = "Rejecting";

export const STUCK_REJECTED = "Rejected";

export const STUCK_FILE_KEPT = "File kept";

export const STUCK_FILE_DELETED = "File deleted";

export const STUCK_MORE_FOLLOW =
  "More follow as these leave the list. All are in Whisparr's Activity → Queue.";

export const STUCK_NOTHING_SENT =
  "No download needs a decision, or Whisparr cannot reach its download client. If you expected one, look in Whisparr's Activity → Queue.";

export const STUCK_NOT_A_SCENE = "This download is not a scene.";

export const STUCK_SCENE_HAS_FILE = "Whisparr already has a file for this scene.";

export const STUCK_SEVERAL_FILES = "The download has several files.";

export const STUCK_FILE_NOT_READ = "Whisparr could not read the file.";

export const STUCK_LEFT = "This download left the list.";

/** The row then shows what Whisparr has now. */
export const STUCK_CHANGED = "This download changed in Whisparr. Compare it again.";

export const STUCK_NOT_IMPORTED =
  "Whisparr did not import the file. The reason is in Whisparr's System → Log Files.";

/** Whisparr can have done it all the same. The list is read again then, and shows it. */
export const STUCK_REJECT_NOT_ANSWERED = "Whisparr did not answer. Try again.";

/** Whisparr would delete the file under that import. */
export const STUCK_REJECT_WHILE_IMPORTING =
  "Not rejected. Whisparr is importing a file for this scene now.";

/** Whisparr would take the download off its queue and block nothing. */
export const STUCK_REJECT_NO_RECORD =
  "Not rejected. Whisparr has no record of this release, so it cannot block it. Look in Whisparr's Activity → Queue.";

/**
 * True with Cove's box for the file ticked, not ticked and not shown. Both names have a label, because
 * Whisparr can have downloaded the release for another scene than the one the row shows.
 *
 * @param release the name of the download
 * @param afterReject null while it is not known yet
 */
export function stuckRejectQuestion(release: string, afterReject: StuckAfterReject | null): string {
  const downloadedFor = afterReject?.title ? `\nDownloaded for: ${afterReject.title}` : "";
  return [
    `Release: ${release}${downloadedFor}`,
    `Whisparr blocks this release and does not download it again. ${afterReject === null ? STUCK_CHECKING : NEXT_SEARCH[afterReject.search]}`,
    "The download stays in your download client, and a torrent keeps seeding, unless you also delete it.",
    "To allow the release again, remove it from Whisparr's Activity → Blocklist.",
  ].join("\n\n");
}

const STUCK_CHECKING = "Checking if Whisparr will search for another release.";

// A download can be of a movie too.
const NEXT_SEARCH: Record<StuckAfterReject["search"], string> = {
  searches: "It then searches for another release.",
  notMonitored:
    "The scene or movie is not monitored, so Whisparr does not search for another release.",
  notReleased:
    "Whisparr does not list the scene or movie as released yet, so it does not search for another release.",
  turnedOff: "The search for another release is turned off in Whisparr.",
  picked:
    "You picked this release yourself in Whisparr, so Whisparr does not search for another one.",
  noIndexer:
    "No indexer in Whisparr has automatic search on, so Whisparr does not search for another release.",
  unknown: "Cove could not read whether Whisparr then searches for another release.",
};

/** @param objection in Whisparr's own words, or null for an account that may not read them */
export function stuckFileRefused(objection: string | null): string {
  if (objection === null) return "Whisparr refused the file.";
  const ends = /[.!?]$/.test(objection) ? "" : ".";
  return `Whisparr refused the file. ${objection}${ends}`;
}

export function stuckWaiting(count: number, shown: number): string {
  const waiting = `${groupThousands(count)} waiting`;
  return count > shown ? `${waiting}, ${groupThousands(shown)} shown` : waiting;
}
