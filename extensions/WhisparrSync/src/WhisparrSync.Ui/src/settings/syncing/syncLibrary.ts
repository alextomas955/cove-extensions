import type { DeletedFileBehavior, SyncPreviewView } from "../../wire";
import {
  SYNC_ALSO_MONITORS_EACH,
  SYNC_CAN_TAKE_HOURS,
  SYNC_CONFIRM_DELETED_FILES,
  SYNC_IS_COUNTING,
  SYNC_IS_STARTING,
  SYNC_NOTHING_IDENTIFIED,
  SYNC_NOTHING_MONITORED_OR_DOWNLOADED,
  syncOffersScenes,
  syncSkips,
} from "./syncCopy";

/**
 * Cove's Videos page with the filter its own Remote ID criterion writes into the address. Cove
 * matches the endpoint by its exact spelling, so a video with a StashDB ID under another spelling
 * is listed although the count did not skip it.
 */
export function skippedVideosHref(endpoint: string): string {
  const filters = {
    remoteIdCriterion: { value: endpoint, modifier: "EQUALS" },
    remoteIdValueCriterion: { value: "", modifier: "IS_NULL" },
  };
  const query = new URLSearchParams({ filters: JSON.stringify(filters), view: "tagger" });
  return `/videos?${query.toString()}`;
}

export type SyncCounts = Omit<SyncPreviewView, "countedAt" | "endpoint">;

export interface SyncControlState {
  readonly setupReason: string | null;
  readonly starting: boolean;
  readonly counting: boolean;
  readonly counts: SyncCounts;
}

/**
 * A run adds what Whisparr lacks, links the files of what it has, and with the monitor choice on
 * monitors every scene. Where all three are done, only its check for deleted or replaced files is
 * left. The count finds no replaced file, because Whisparr still records the old one.
 */
export function onlyChecksDeletedFiles(counts: SyncCounts, monitorAlso: boolean): boolean {
  return !monitorAlso && counts.notYetThere === 0 && counts.withNoFileRecorded === 0;
}

/** @param deletedFileBehavior the stored setting, because the run does not see an unsaved one */
export function syncConfirmation(
  counts: SyncCounts,
  monitorAlso: boolean,
  deletedFileBehavior: DeletedFileBehavior,
): string {
  if (onlyChecksDeletedFiles(counts, monitorAlso))
    return SYNC_CONFIRM_DELETED_FILES[deletedFileBehavior];
  const covers = syncOffersScenes(counts.notYetThere, counts.alreadyThere);
  const skips = counts.skipped === 0 ? "" : syncSkips(counts.skipped, counts.source);
  const monitoring = monitorAlso ? SYNC_ALSO_MONITORS_EACH : SYNC_NOTHING_MONITORED_OR_DOWNLOADED;
  return `${covers}${skips}. ${monitoring} ${SYNC_CAN_TAKE_HOURS}`;
}

export function syncDisabledReason(state: SyncControlState): string | null {
  if (state.setupReason !== null) return state.setupReason;
  if (state.starting) return SYNC_IS_STARTING;
  // A count that ends after the run starts would put back counts from before the run.
  if (state.counting) return SYNC_IS_COUNTING;
  return state.counts.notYetThere + state.counts.alreadyThere === 0
    ? SYNC_NOTHING_IDENTIFIED
    : null;
}
