/**
 * What the sync section's confirmation covers, and why its sync control cannot be pressed.
 *
 * Relative imports only, so this module runs with no environment.
 */
import type { MetadataSource, SyncPreviewView } from "../wire";
import {
  SYNC_ALSO_MONITORS_EACH,
  SYNC_IS_COUNTING,
  SYNC_IS_STARTING,
  SYNC_NOTHING_IDENTIFIED,
  SYNC_NOTHING_LEFT_TO_SYNC,
  SYNC_NOTHING_MONITORED_OR_DOWNLOADED,
  syncOffersScenes,
  syncSkips,
} from "./settingsCopy";

/**
 * Cove's Videos page in its Tagger view, filtered to the videos with no Remote ID under `endpoint`.
 * The filter is the one Cove's own Remote ID criterion writes into the address, with the endpoint
 * named and the value missing. Cove matches the endpoint by its exact spelling, so a video carrying
 * a StashDB ID only under another spelling is listed although the count did not skip it.
 *
 * @param endpoint the Remote ID endpoint the count read the library's identifiers under
 */
export function skippedVideosHref(endpoint: string): string {
  const filters = {
    remoteIdCriterion: { value: endpoint, modifier: "EQUALS" },
    remoteIdValueCriterion: { value: "", modifier: "IS_NULL" },
  };
  const query = new URLSearchParams({ filters: JSON.stringify(filters), view: "tagger" });
  return `/videos?${query.toString()}`;
}

/**
 * The identified scenes the instance does not hold, the ones it does, the ones carrying no metadata
 * id, and how many of the held entries it records no file against.
 */
export type SyncCounts = Omit<SyncPreviewView, "countedAt" | "source" | "endpoint">;

export interface SyncControlState {
  /** Why nothing can be sent while a setup check fails, or null once every check passed. */
  readonly setupReason: string | null;
  /** Whether the enqueue request itself is in flight. */
  readonly starting: boolean;
  /** Whether a count is in flight. */
  readonly counting: boolean;
  readonly counts: SyncCounts;
  readonly monitorAlso: boolean;
}

/**
 * What the confirmation states before the run starts.
 *
 * @param source the source the count was read in, which `SyncCounts` does not carry
 */
export function syncConfirmation(
  counts: SyncCounts,
  source: MetadataSource,
  monitorAlso: boolean,
): string {
  const covers = syncOffersScenes(counts.notYetThere, counts.alreadyThere);
  const skips = counts.skipped === 0 ? "" : syncSkips(counts.skipped, source);
  // The switch's own helper states that a monitored scene may upgrade, so this does not repeat it.
  const monitoring = monitorAlso ? SYNC_ALSO_MONITORS_EACH : SYNC_NOTHING_MONITORED_OR_DOWNLOADED;
  return `${covers}${skips}. ${monitoring}`;
}

/**
 * The one reason the sync control cannot be pressed, or null.
 *
 * Exactly one sentence, in the declared order: a control with several reasons states one rather
 * than three.
 *
 * The last reason reads all three of what a run does. It registers what is not yet there, it hands
 * over the files of what is, and with the monitor choice on it marks every scene the reader owns
 * monitored, including one the instance already holds. Any one of the three outstanding is work,
 * so nothing is left only where all three are spent.
 */
export function syncDisabledReason(state: SyncControlState): string | null {
  if (state.setupReason !== null) return state.setupReason;
  if (state.starting) return SYNC_IS_STARTING;
  // A count that ends after the run starts would put back counts from before the run.
  if (state.counting) return SYNC_IS_COUNTING;
  // Checked before the monitor choice, which would otherwise enable a run with nothing to mark.
  if (state.counts.notYetThere + state.counts.alreadyThere === 0) return SYNC_NOTHING_IDENTIFIED;
  if (!state.monitorAlso && state.counts.notYetThere === 0 && state.counts.withNoFileRecorded === 0)
    return SYNC_NOTHING_LEFT_TO_SYNC;
  return null;
}
