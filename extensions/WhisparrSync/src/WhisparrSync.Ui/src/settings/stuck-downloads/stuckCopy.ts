import { groupThousands } from "../../common/ui/copy";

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

/**
 * True with Cove's box for the file ticked, not ticked and not shown.
 *
 * @param title null for a movie or a JAV title, which the row does not name
 */
export function stuckRejectQuestion(title: string | null): string {
  const scene = title === null ? "the title" : `“${title}”`;
  return [
    `Whisparr blocks this release and does not download it again. If ${scene} is monitored, Whisparr then searches for another release, unless you turned that off in Whisparr.`,
    "The download stays in the download program, and a torrent goes on seeding, unless you also delete it.",
    "To allow the release again, remove it from Whisparr's Activity → Blocklist.",
  ].join("\n\n");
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
