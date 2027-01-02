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

export function syncWithoutAFile(count: number): string {
  return `${groupThousands(count)} without a file`;
}

export const SYNC_ADD_THE_IDS = "Add IDs in the Tagger view, then select Count again.";

export const SYNC_SHOW_SKIPPED_VIDEOS = "Show these videos";

export function syncCountedSentence(when: string): string {
  return `Last count: ${when}.`;
}

/** Announced as the figures appear, in the words of the count's job. */
export function syncCountFinishedSentence(counts: {
  notYetThere: number;
  alreadyThere: number;
  withNoFileRecorded: number;
  skipped: number;
  source: MetadataSource;
}): string {
  const noFile =
    counts.withNoFileRecorded === 0 ? "" : ` (${syncWithoutAFile(counts.withNoFileRecorded)})`;
  return `Count finished: ${groupThousands(counts.notYetThere)} not yet in Whisparr, ${groupThousands(counts.alreadyThere)} already in Whisparr${noFile}, ${groupThousands(counts.skipped)} skipped (no ${SOURCE_NAME[counts.source]} ID).`;
}

export const SYNC_COUNTED_BEFORE_LAST_SYNC = "These figures are from before the last sync.";

export const SYNC_COUNT_DID_NOT_FINISH = "Cove could not finish the count. Try again.";

export const SYNC_RECOUNT_DID_NOT_FINISH =
  "Cove could not count again after the sync. Select Count again.";

export const SYNC_IS_COUNTING = "Counting what would sync.";

export const SYNC_LIBRARY = "Sync library to Whisparr";

export const SYNC_REGISTERS_THE_SCENES_YOU_OWN =
  "Adds your scenes to Whisparr and links your files. Nothing is downloaded unless you also monitor the scenes.";

export const SYNC_ALSO_MONITOR = "Also monitor your scenes in Whisparr";

export const SYNC_ONLY_CHECKS_DELETED_FILES =
  "Nothing to add. The sync only checks for deleted or replaced files.";

/** By what the user chose for a scene whose file is deleted. */
export const SYNC_CONFIRM_DELETED_FILES: Record<DeletedFileBehavior, string> = {
  unmonitor:
    "Cove checks for deleted or replaced files, and Whisparr stops monitoring the scenes whose files you deleted. Nothing is downloaded.",
  exclude:
    "Cove checks for deleted or replaced files, and Whisparr excludes the scenes whose files you deleted. Nothing is downloaded.",
  keepMonitored:
    "Cove checks for deleted or replaced files. The scenes whose files you deleted stay monitored, so Whisparr can download them again.",
};

export function syncNothingIdentified(source: MetadataSource): string {
  return `Cove found no video with a ${SOURCE_NAME[source]} ID to sync.`;
}

export const SYNC_IS_RUNNING = "The sync is running.";

export const SYNC_PROGRESS = "Library sync progress";

export const SYNC_COUNT_PROGRESS = "Count progress";

export function syncScenesDone(done: number, total: number): string {
  return `${groupThousands(done)} of ${counted(total, "scene")} done`;
}

export function syncScenesCounted(done: number, total: number): string {
  return `${groupThousands(done)} of ${counted(total, "scene")} counted`;
}

export function syncCountIsShort(total: number): string {
  return `${counted(total, "scene")}. This takes a few seconds.`;
}

export const SYNC_TIME_LEFT_UNKNOWN = "Calculating the time left.";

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
  return `${counted(failed, "scene")} failed so far.`;
}

export function syncScenesFailed(failed: number): string {
  return `${counted(failed, "scene")} failed.`;
}

export const SYNC_IS_FINISHING = "Checking for deleted or replaced files and counting again.";

export const SYNC_YOU_CAN_LEAVE = "You can leave this page. Keep Cove running until the sync ends.";

export const SYNC_IS_A_JOB_TOO = "This job is also in Settings → Operations → Jobs.";

export const SYNC_IS_STARTING = "Starting the sync.";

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

export const SYNC_ALSO_MONITORS_EACH =
  "Whisparr monitors each scene once your file is linked. It may then download better files and delete the old ones, even if you added them yourself.";

export const SYNC_NOTHING_MONITORED_OR_DOWNLOADED = "Nothing is monitored or downloaded.";

export const SYNC_CAN_TAKE_HOURS = "A large library can take hours. You can keep using Cove.";

export const SYNC_MONITORED_MAY_UPGRADE =
  "Whisparr may then download better files and delete the old ones, even if you added them yourself.";
