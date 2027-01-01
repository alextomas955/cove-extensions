import type { DeletedFileBehavior, MetadataSource } from "../../wire";
// The e2e specs load this module under Node, which resolves only an explicit extension.
import { SOURCE_NAME, counted, groupThousands } from "../../common/ui/copy.ts";

export const SYNC_TITLE = "Library sync";

export const SYNC_COUNT = "Count what would sync";

export const SYNC_COUNT_AGAIN = "Count again";

/** Each names its own noun, so no number has a plural to disagree with. */
export const SYNC_NOT_YET_IN_WHISPARR = "Not yet in Whisparr";

export const SYNC_ALREADY_IN_WHISPARR = "Already in Whisparr";

export function syncSkippedLabel(source: MetadataSource): string {
  return `Skipped, no ${SOURCE_NAME[source]} ID`;
}

export function syncNoFileRecordedSentence(count: number): string {
  return `${groupThousands(count)} with no file recorded`;
}

export function syncSkippedReason(source: MetadataSource): string {
  const name = SOURCE_NAME[source];
  return `Whisparr finds scenes only by ${name} ID. Add ${name} IDs to these videos in the Tagger view of Videos. Then select Count again.`;
}

export const SYNC_SHOW_SKIPPED_VIDEOS = "Show these videos";

export function syncCountedSentence(when: string): string {
  return `Last count: ${when}.`;
}

/** Announced as the figures appear. */
export function syncCountFinishedSentence(counts: {
  notYetThere: number;
  alreadyThere: number;
  skipped: number;
  source: MetadataSource;
}): string {
  return `Count finished: ${groupThousands(counts.notYetThere)} not yet in Whisparr, ${groupThousands(counts.alreadyThere)} already in Whisparr, ${groupThousands(counts.skipped)} skipped with no ${SOURCE_NAME[counts.source]} ID.`;
}

export const SYNC_COUNTED_BEFORE_LAST_SYNC = "These figures are from before the last sync.";

export const SYNC_COUNT_DID_NOT_FINISH = "Cove could not finish the count. Try again.";

export const SYNC_RECOUNT_DID_NOT_FINISH =
  "Cove could not count again after the sync. Select Count again.";

export const SYNC_IS_COUNTING = "Cove is counting what would sync.";

export const SYNC_LIBRARY = "Sync library to Whisparr";

export const SYNC_REGISTERS_THE_SCENES_YOU_OWN =
  "Adds the scenes you have to Whisparr and links your files to them, so Whisparr does not show them as missing.";

export const SYNC_ALSO_MONITOR = "Also monitor your scenes in Whisparr";

export const SYNC_ONLY_CHECKS_DELETED_FILES =
  "Nothing to add. The sync only checks for deleted or replaced files.";

/** By what the user chose for a scene whose file is deleted. */
export const SYNC_CONFIRM_DELETED_FILES: Record<DeletedFileBehavior, string> = {
  unmonitor:
    "Nothing is left to add. Cove checks for deleted or replaced files, and Whisparr stops monitoring the scenes whose files you deleted. Nothing is downloaded.",
  exclude:
    "Nothing is left to add. Cove checks for deleted or replaced files, and Whisparr excludes the scenes whose files you deleted. Nothing is downloaded.",
  keepMonitored:
    "Nothing is left to add. Cove checks for deleted or replaced files. The scenes whose files you deleted stay monitored, so Whisparr can download them again.",
};

export const SYNC_NOTHING_IDENTIFIED = "Cove found no identified scenes to sync.";

export const SYNC_IS_RUNNING = "The sync is running.";

export const SYNC_PROGRESS = "Library sync progress";

export const SYNC_COUNT_PROGRESS = "Count progress";

export function syncScenesDone(done: number, total: number): string {
  return `${groupThousands(done)} of ${counted(total, "scene")} done`;
}

export function syncScenesCounted(done: number, total: number): string {
  return `${groupThousands(done)} of ${counted(total, "scene")} counted`;
}

export function syncCountMovesInSteps(scenes: number): string {
  return `The count moves in steps of ${counted(scenes, "scene")}.`;
}

export function syncCountIsShort(total: number): string {
  return `${counted(total, "scene")}. This takes a few seconds.`;
}

export const SYNC_TIME_LEFT_UNKNOWN = "Cove cannot estimate the time left yet.";

const MINUTE = 60;
const HOUR = 60 * MINUTE;
const DAY = 24 * HOUR;

export function syncTimeLeft(seconds: number): string {
  return `About ${timeSpan(seconds)} left.`;
}

/** Rounds first, so 59.8 minutes read as 1 hour and not as 60 minutes. */
function timeSpan(seconds: number): string {
  const minutes = Math.max(1, Math.round(seconds / MINUTE));
  if (minutes < 60) return counted(minutes, "minute");
  const hours = Math.round(seconds / HOUR);
  return hours < 48 ? counted(hours, "hour") : counted(Math.round(seconds / DAY), "day");
}

export function syncScenesFailedSoFar(failed: number): string {
  return `${counted(failed, "scene")} failed so far. Cove continues with the rest.`;
}

export function syncScenesFailed(failed: number): string {
  return `${counted(failed, "scene")} failed.`;
}

export const SYNC_IS_FINISHING =
  "Cove is checking for deleted or replaced files and counting again.";

export const SYNC_YOU_CAN_LEAVE = "You can leave this page. Keep Cove running until the sync ends.";

export const SYNC_IS_A_JOB_TOO = "This job is also in Settings → Operations → Jobs.";

export const SYNC_IS_STARTING = "Cove is starting the sync.";

export function syncLastSyncedSentence(when: string): string {
  return `Last sync: ${when}.`;
}

/** Where Cove stopped during the sync. */
export const SYNC_LAST_DID_NOT_FINISH = "The last sync did not finish. Run it again.";

/**
 * Names no place to read why a scene failed, because Cove's job record carries only counts.
 *
 * @param line the job's summary, or its error where it wrote no summary
 */
export function syncResultSentence(line: string): string {
  return `${line}${line.endsWith(".") ? "" : "."}`;
}

/** The scenes the run adds, and those already in Whisparr that it links files to. */
export function syncOffersScenes(adds: number, alreadyThere: number): string {
  if (adds === 0 && alreadyThere === 0) return "Adds no scenes to Whisparr";
  if (adds === 0)
    return `Links your files to the ${counted(alreadyThere, "scene")} already in Whisparr`;
  const added = `Adds ${counted(adds, "new scene")} to Whisparr`;
  const linked = `and links your files to ${adds === 1 ? "it" : "them"}`;
  return alreadyThere === 0
    ? `${added} ${linked}`
    : `${added} ${linked} and to the ${groupThousands(alreadyThere)} already there`;
}

/** Follows what the run covers, so it opens on a comma. */
export function syncSkips(count: number, source: MetadataSource): string {
  return `, skipping ${groupThousands(count)} with no ${SOURCE_NAME[source]} ID`;
}

export const SYNC_ALSO_MONITORS_EACH =
  "Whisparr monitors each one, except scenes whose file it does not get. A later sync can monitor those.";

export const SYNC_NOTHING_MONITORED_OR_DOWNLOADED = "Nothing is monitored or downloaded.";

export const SYNC_CAN_TAKE_HOURS =
  "A large library can take hours, but you can keep using Cove, and starting the sync again does not add a scene twice.";

export const SYNC_MONITORED_MAY_UPGRADE =
  "Whisparr may then download better files and delete the old ones, also if you added them yourself.";
