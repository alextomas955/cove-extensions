/** The sentences of the library sync. */
import type { MetadataSource } from "../../wire";
// The e2e specs load this module under Node, which resolves only an explicit extension.
import { SOURCE_NAME, counted, groupThousands } from "../../common/ui/copy.ts";

export const SYNC_TITLE = "Library sync";

export const SYNC_COUNT = "Count what would sync";

export const SYNC_COUNT_AGAIN = "Count again";

/** The three figures, each naming its own noun so no number has a plural to disagree with. */
export const SYNC_NOT_YET_IN_WHISPARR = "Not yet in Whisparr";

export const SYNC_ALREADY_IN_WHISPARR = "Already in Whisparr";

export function syncSkippedLabel(source: MetadataSource): string {
  return `Skipped, no ${SOURCE_NAME[source]} ID`;
}

/**
 * Of what Whisparr already holds, how much it records no file for. Those are what a run still has
 * to hand over once there is nothing left to register.
 */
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

/** What a finished count found, stated once for a screen reader as the figures appear. */
export function syncCountFinishedSentence(counts: {
  notYetThere: number;
  alreadyThere: number;
  skipped: number;
  source: MetadataSource;
}): string {
  return `Count finished: ${groupThousands(counts.notYetThere)} not yet in Whisparr, ${groupThousands(counts.alreadyThere)} already in Whisparr, ${groupThousands(counts.skipped)} skipped with no ${SOURCE_NAME[counts.source]} ID.`;
}

/** Stands in place of the count's age while the count after the last sync did not finish. */
export const SYNC_COUNTED_BEFORE_LAST_SYNC = "These figures are from before the last sync.";

export const SYNC_COUNT_DID_NOT_FINISH = "Cove could not finish the count. Try again.";

/** The count a sync takes when it ends, when that count did not finish. */
export const SYNC_RECOUNT_DID_NOT_FINISH =
  "Cove could not count again after the sync. Select Count again.";

export const SYNC_IS_COUNTING = "Cove is counting what would sync.";

export const SYNC_LIBRARY = "Sync library to Whisparr";

export const SYNC_REGISTERS_THE_SCENES_YOU_OWN =
  "Adds the scenes you have to Whisparr and links your files to them, so Whisparr does not show them as missing.";

/** The monitor choice, made at press time rather than stored. */
export const SYNC_ALSO_MONITOR = "Also monitor your scenes in Whisparr";

/**
 * A run adds scenes and then links files, so there is nothing left only once both are done.
 */
export const SYNC_NOTHING_LEFT_TO_SYNC =
  "Every identified scene in your library is already in Whisparr, with a file.";

export const SYNC_NOTHING_IDENTIFIED = "Cove found no identified scenes to sync.";

export const SYNC_ALREADY_RUNNING =
  "The sync is running. Its progress is in Settings → Operations → Jobs.";

export const SYNC_IS_STARTING = "Cove is starting the sync.";

export function syncLastSyncedSentence(when: string): string {
  return `Last sync: ${when}.`;
}

/**
 * How the last sync ended, in the job's own words, beside the line that says when it ran.
 *
 * Names no place to read why a scene failed: Cove's job record carries only counts.
 *
 * @param line the job's summary, or its error where it wrote no summary
 */
export function syncResultSentence(line: string): string {
  return `${line}${line.endsWith(".") ? "" : "."}`;
}

/**
 * What the confirmation covers: the scenes the run adds, and the ones already in Whisparr that it
 * links files to. A side with nothing in it is left out.
 */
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

/**
 * What the confirmation says about the entries the run passes over, where the count found any.
 *
 * Follows what the run covers rather than standing alone, so it opens on a comma.
 *
 * @param source the source the count was read in
 */
export function syncSkips(count: number, source: MetadataSource): string {
  return `, skipping ${groupThousands(count)} with no ${SOURCE_NAME[source]} ID`;
}

export const SYNC_ALSO_MONITORS_EACH = "Whisparr monitors each one.";

export const SYNC_NOTHING_MONITORED_OR_DOWNLOADED = "Nothing is monitored or downloaded.";

export const SYNC_MONITORED_MAY_UPGRADE = "Whisparr may then download better copies of them.";
