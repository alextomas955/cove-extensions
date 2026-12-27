/** The sentences of the monitor control and of a selection of studios or performers. */
import type { MonitorScope, WhisparrEntityKind } from "../wire";
// The e2e specs load this module under Node, which resolves only an explicit extension.
import {
  MARKER_NOT_LINKED,
  STATE_MONITORED,
  STATE_NOT_ADDED,
  STATE_STATUS_UNKNOWN,
  STATE_UNMONITORED,
} from "../common/ui/copy.ts";

export const UNMONITOR_KEEPS_MONITORED_SCENES = "Scenes already monitored can still download.";

/** The entity control's own name while Whisparr does not have the entity. */
export const WHISPARR_NOT_MONITORED = `Whisparr: ${STATE_NOT_ADDED}`;

export const WHISPARR_IN_WHISPARR_NOT_MONITORED = `Whisparr: ${STATE_UNMONITORED}`;

export const WHISPARR_MONITORED = `Whisparr: ${STATE_MONITORED}`;

export const WHISPARR_STATUS_UNKNOWN = `Whisparr: ${STATE_STATUS_UNKNOWN}`;

export const WHISPARR_NOT_CONNECTED = "Whisparr: Not connected";

export const WHISPARR_NO_USABLE_ID = `Whisparr: ${MARKER_NOT_LINKED}`;

/** The label on the row that names a studio's scope, for an account that cannot change it. */
export const MONITOR_SCOPE_FACT = "Scope";

export const MONITOR_SCOPE_VALUE: Record<MonitorScope, string> = {
  futureScenes: "New releases",
  allScenes: "All scenes",
};

/** Each monitor scope as it reads after "Monitored". */
const SCOPE_NAME: Record<MonitorScope, string> = {
  futureScenes: "new releases",
  allScenes: "all scenes",
};

export function whisparrMonitoredName(scope: MonitorScope): string {
  return `${WHISPARR_MONITORED}, ${SCOPE_NAME[scope]}`;
}

export function monitoredScopeResult(scope: MonitorScope): string {
  return `${STATE_MONITORED}: ${SCOPE_NAME[scope]}.`;
}

export function stoppedMonitoringResult(noun: WhisparrEntityKind): string {
  return `Whisparr stopped monitoring this ${noun}.`;
}

/** A scope change on an entity Whisparr stopped monitoring after the menu read it. */
export function scopeNeedsMonitoring(noun: WhisparrEntityKind): string {
  return `Whisparr does not monitor this ${noun} now. Select the row again to monitor it.`;
}

export const SEARCHING_FOR_MONITORED_SCENES = "Whisparr is searching for the monitored scenes.";

export const ACTION_ADD_MY_SCENES = "Add my scenes";

export const ACTION_LINK_MY_FILES = "Link my files";

export const ACTION_SEARCH_ALL_MONITORED = "Search all monitored";

export const ADD_MY_SCENES_DETAIL =
  "Adds and links your scenes that Whisparr does not have. Nothing is downloaded.";

export const LINK_MY_FILES_DETAIL =
  "Tells Whisparr which of its scenes you have. Nothing is downloaded.";

export const SEARCH_ALL_MONITORED_DETAIL = "Whisparr searches now and downloads what it finds.";

export function searchAllMonitoredConfirmation(count: number, kind: WhisparrEntityKind): string {
  const covered = count === 1 ? `this ${kind}` : `these ${kind}s`;
  return `Whisparr searches for every scene it monitors for ${covered} and downloads what it finds. That can include better files for scenes you have.`;
}
