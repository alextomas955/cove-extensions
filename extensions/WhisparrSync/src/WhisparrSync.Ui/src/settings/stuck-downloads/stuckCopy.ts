import { groupThousands } from "../../common/ui/copy";
import type { StuckAfterReject } from "../../wire";

export const STUCK_TITLE = "Downloads that need a decision";

export const STUCK_IMPORT = "Import";

/** Drawn after the name of the button, as is the one of Reject. */
export const STUCK_IMPORT_WHEN = "only if the name fits the scene below it.";

export const STUCK_REJECT = "Reject";

export const STUCK_REJECT_WHEN = "if it is another scene. Whisparr cannot check that.";

export const STUCK_REJECT_TITLE = "Reject download";

export const STUCK_DOWNLOAD = "Download";

export const STUCK_SCENE = "Scene";

export const STUCK_DATE = "Date";

export const STUCK_STUDIO = "Studio";

export const STUCK_PERFORMERS = "Performers";

export const STUCK_NO_SCENE = "Whisparr does not know the scene";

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
  "Whisparr reports no such download. It also reports none when it cannot reach its download program. Look in Whisparr's Activity → Queue.";

export const STUCK_NOT_READ = "Cove could not read this list";

export const STUCK_NEEDS_A_DECISION = "Need a decision";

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
 * True with Cove's box for the file ticked, not ticked and not shown.
 *
 * @param afterReject null while it is not known yet
 */
export function stuckRejectQuestion(afterReject: StuckAfterReject | null): string {
  return [
    `Whisparr blocks this release and does not download it again. ${afterReject === null ? STUCK_CHECKING : nextSearch(afterReject)}`,
    "The download stays in the download program, and a torrent goes on seeding, unless you also delete it.",
    "To allow the release again, remove it from Whisparr's Activity → Blocklist.",
  ].join("\n\n");
}

const STUCK_CHECKING = "Cove is checking whether Whisparr then searches for another release.";

function nextSearch({ search, title }: StuckAfterReject): string {
  switch (search) {
    case "searches":
      return `It then searches for another release of “${title}”.`;
    case "notMonitored":
      return `“${title}” is not monitored, so Whisparr does not search for another release.`;
    case "notReleased":
      return `Whisparr does not list “${title}” as released yet, so it does not search for another release.`;
    case "turnedOff":
      return "The search for another release is turned off in Whisparr.";
    case "picked":
      return "You picked this release yourself in Whisparr, so Whisparr does not search for another one.";
    case "noIndexer":
      return "No indexer in Whisparr has automatic search on, so Whisparr does not search for another release.";
    case "unknown":
      return "Cove could not read whether Whisparr then searches for another release.";
  }
}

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
