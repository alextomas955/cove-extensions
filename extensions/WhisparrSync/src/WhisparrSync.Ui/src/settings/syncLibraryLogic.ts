/**
 * How the sync section's numbers read, and what its count control says at each state.
 *
 * Relative imports only, so this module runs with no environment.
 */
import {
  ACTION_REFRESH,
  CONNECT_NOT_CONFIGURED,
  MONITOR_ALL_DOWNLOADS_NOTHING_BY_ITSELF,
  SYNC_ALREADY_RUNNING,
  SYNC_ALSO_MONITORS_EACH,
  SYNC_COUNT,
  SYNC_DOWNLOADS_NOTHING,
  SYNC_IS_COUNTING,
  SYNC_IS_STARTING,
  SYNC_ALSO_LINKS_WHAT_YOU_OWN,
  SYNC_MONITORS_NOTHING,
  SYNC_NEEDS_A_COUNT_FIRST,
  SYNC_NOTHING_LEFT_TO_SYNC,
  SYNC_OFFERS_ONE_SCENE,
  SYNC_SKIPS_ONE,
  groupThousands,
  syncOffersScenes,
  syncSkipsMany,
  syncStillToHandOver,
} from "../common/ui/copy";

export interface CountControl {
  readonly name: string;
  /** Why the control is unavailable, or null when it is available. */
  readonly reason: string | null;
}

/**
 * The name is one of two fixed constants and interpolates neither, so the control has no
 * variable-length text. A failed count leaves it pressable: the failure belongs in the preview
 * region, not on the control that would retry it.
 */
export function countControl(counting: boolean, hasResult: boolean): CountControl {
  return {
    name: hasResult ? ACTION_REFRESH : SYNC_COUNT,
    reason: counting ? SYNC_IS_COUNTING : null,
  };
}

/**
 * The identified scenes the instance does not hold, the ones it does, and the ones carrying no
 * metadata id.
 *
 * Declared here rather than imported from the wire module, so this module stays free of every other
 * module. The read's own view satisfies it.
 */
export interface SyncCounts {
  readonly notYetThere: number;
  readonly alreadyThere: number;
  readonly skipped: number;
  /** How many of the entries the instance holds it records no file against. */
  readonly withNoFileRecorded: number;
}

export interface SyncControlState {
  /** The page's own reason nothing here can act on the stored connection, or null. */
  readonly sharedReason: string | null;
  readonly noConnection: boolean;
  readonly syncRunning: boolean;
  /** Whether the enqueue request itself is in flight. */
  readonly starting: boolean;
  /** The counts held, or null when none are. */
  readonly counts: SyncCounts | null;
  readonly monitorAlso: boolean;
}

/** Every entry in the reader's library that carries a metadata id. */
function offered(counts: SyncCounts): number {
  return counts.notYetThere + counts.alreadyThere;
}

/**
 * What the confirmation states before the run starts.
 *
 * The clause saying registering downloads nothing is the reason the dialog exists, so it is stated
 * at every size: a gesture reaching a whole library reads as a download of that size otherwise.
 */
export function syncConfirmation(counts: SyncCounts, monitorAlso: boolean): string {
  const count = offered(counts);
  const covers = count === 1 ? SYNC_OFFERS_ONE_SCENE : syncOffersScenes(groupThousands(count));

  const skips =
    counts.skipped === 0
      ? ""
      : counts.skipped === 1
        ? SYNC_SKIPS_ONE
        : syncSkipsMany(groupThousands(counts.skipped));

  // Stated before what the run does, because it is the reason to press where everything is already
  // registered. Left out at zero, where it would read as a report that nothing is outstanding and
  // then be followed by a run that hands files over anyway.
  const outstanding =
    counts.withNoFileRecorded === 0
      ? ""
      : `${syncStillToHandOver(groupThousands(counts.withNoFileRecorded), counts.withNoFileRecorded)} `;

  const monitoring = monitorAlso
    ? `${SYNC_ALSO_MONITORS_EACH} ${MONITOR_ALL_DOWNLOADS_NOTHING_BY_ITSELF}`
    : SYNC_MONITORS_NOTHING;

  return (
    `${covers}${skips}. ${outstanding}${monitoring} ` +
    `${SYNC_ALSO_LINKS_WHAT_YOU_OWN} ${SYNC_DOWNLOADS_NOTHING}`
  );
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
  if (state.sharedReason !== null) return state.sharedReason;
  if (state.noConnection) return CONNECT_NOT_CONFIGURED;
  if (state.syncRunning) return SYNC_ALREADY_RUNNING;
  if (state.starting) return SYNC_IS_STARTING;
  if (state.counts === null) return SYNC_NEEDS_A_COUNT_FIRST;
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
