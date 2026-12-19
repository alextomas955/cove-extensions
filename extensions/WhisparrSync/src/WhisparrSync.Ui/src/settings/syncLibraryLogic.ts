/**
 * How the sync section's numbers read, and what its count control says at each state.
 *
 * Relative imports only, so this module runs with no environment.
 */
import type { MetadataSource, SyncPreviewView } from "../wire";
import {
  SYNC_ALREADY_RUNNING,
  SYNC_ALSO_MONITORS_EACH,
  SYNC_COUNT,
  SYNC_COUNT_AGAIN,
  SYNC_IS_COUNTING,
  SYNC_IS_STARTING,
  SYNC_NEEDS_A_COUNT_FIRST,
  SYNC_NOTHING_IDENTIFIED,
  SYNC_NOTHING_LEFT_TO_SYNC,
  SYNC_NOTHING_MONITORED_OR_DOWNLOADED,
  syncOffersScenes,
  syncSkips,
} from "./settingsCopy";

export interface CountControl {
  readonly name: string;
  /** Why the control is unavailable, or null when it is available. */
  readonly reason: string | null;
}

export interface CountControlState {
  readonly counting: boolean;
  readonly hasResult: boolean;
  readonly syncRunning: boolean;
  /** Why Whisparr cannot be reached for a count, or null once the connection check passed. */
  readonly connectionReason: string | null;
}

/**
 * The name is one of two fixed constants and interpolates neither, so the control has no
 * variable-length text. A failed count leaves it pressable: the failure belongs in the preview
 * region, not on the control that would retry it.
 *
 * A run in flight holds it, because the run counts again when it ends and a count taken part way
 * describes a library the run is still changing.
 */
export function countControl(state: CountControlState): CountControl {
  let reason = state.connectionReason;
  if (state.syncRunning) reason = SYNC_ALREADY_RUNNING;
  if (state.counting) reason = SYNC_IS_COUNTING;
  return { name: state.hasResult ? SYNC_COUNT_AGAIN : SYNC_COUNT, reason };
}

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
  readonly syncRunning: boolean;
  /** Whether the enqueue request itself is in flight. */
  readonly starting: boolean;
  /** Whether a count is in flight. */
  readonly counting: boolean;
  /** The counts held, or null when none are. */
  readonly counts: SyncCounts | null;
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
  if (state.syncRunning) return SYNC_ALREADY_RUNNING;
  if (state.starting) return SYNC_IS_STARTING;
  // A count that ends after the run starts would put back counts from before the run.
  if (state.counting) return SYNC_IS_COUNTING;
  if (state.counts === null) return SYNC_NEEDS_A_COUNT_FIRST;
  // Checked before the monitor choice, which would otherwise enable a run with nothing to mark.
  if (state.counts.notYetThere + state.counts.alreadyThere === 0) return SYNC_NOTHING_IDENTIFIED;
  if (!state.monitorAlso && state.counts.notYetThere === 0 && state.counts.withNoFileRecorded === 0)
    return SYNC_NOTHING_LEFT_TO_SYNC;
  return null;
}

/**
 * The one reason the monitor choice cannot be made, or null.
 *
 * A run in flight is the only thing the choice could contradict: it is read at press time. A scene
 * the run could not mark is counted in the run's own ending rather than refused here.
 */
export function monitorToggleReason(state: SyncControlState): string | null {
  if (state.syncRunning) return SYNC_ALREADY_RUNNING;
  if (state.starting) return SYNC_IS_STARTING;
  return null;
}
