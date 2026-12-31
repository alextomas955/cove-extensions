import { groupThousands } from "../../common/ui/copy";

export const STUCK_TITLE = "Downloads that need a decision";

export const STUCK_IMPORT = "Import";

/** Drawn after the name of the button. */
export const STUCK_COMPARE =
  "only if the name fits the scene below it. Whisparr cannot check that.";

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

export const STUCK_MORE_FOLLOW =
  "More follow as these leave the list. All are in Whisparr's Activity → Queue.";

export const STUCK_NOTHING_SENT =
  "Whisparr reports no such download. It also reports none when it cannot reach its download program. Look in Whisparr's Activity → Queue.";

export const STUCK_NOT_READ = "Cove could not read this list";

export const STUCK_NEEDS_A_DECISION = "Need a decision";

const DECIDE_IN_WHISPARR = "Decide in Whisparr.";

export const STUCK_NOT_A_SCENE = `This download is not a scene. ${DECIDE_IN_WHISPARR}`;

export const STUCK_SCENE_HAS_FILE = `Whisparr already has a file for this scene. ${DECIDE_IN_WHISPARR}`;

export const STUCK_SEVERAL_FILES = `The download has several files. ${DECIDE_IN_WHISPARR}`;

export const STUCK_FILE_NOT_READ = "Whisparr could not read the file.";

export const STUCK_LEFT = "This download left the list.";

/** The row then shows what Whisparr has now. */
export const STUCK_CHANGED = "This download changed in Whisparr. Compare it again.";

export const STUCK_NOT_IMPORTED =
  "Whisparr did not import the file. The reason is in Whisparr's System → Log Files.";

/** @param objection in Whisparr's own words, or null for an account that may not read them */
export function stuckFileRefused(objection: string | null): string {
  if (objection === null) return `Whisparr refused the file. ${DECIDE_IN_WHISPARR}`;
  const ends = /[.!?]$/.test(objection) ? "" : ".";
  return `Whisparr refused the file. ${objection}${ends} ${DECIDE_IN_WHISPARR}`;
}

export function stuckWaiting(count: number, shown: number): string {
  const waiting = `${groupThousands(count)} waiting`;
  return count > shown ? `${waiting}, ${groupThousands(shown)} shown` : waiting;
}
