/** The sentences of the monitor control and of a selection of studios or performers. */
import type { MonitorScope, WhisparrEntityKind } from "../wire";
// The e2e specs load this module under Node, which resolves only an explicit extension.
import {
  SCOPE_ALL_SCENES,
  SCOPE_FUTURE_SCENES,
  STATE_MONITORED,
  STATE_NOT_ADDED,
  STATE_STATUS_UNKNOWN,
  STATE_UNMONITORED,
  VERB_LABEL,
  counted,
} from "../common/ui/copy.ts";

/** What unmonitoring a studio or performer leaves in place, stated where it is chosen. */
export const UNMONITOR_KEEPS_MONITORED_SCENES = "Scenes already monitored can still download.";

/** The entity control's own name before its monitored state has been read. */
export const WHISPARR_UNREAD = "Whisparr";

/** The entity control's own name while Whisparr does not have the entity. */
export const WHISPARR_NOT_MONITORED = `Whisparr: ${STATE_NOT_ADDED}`;

/** The same control's name while Whisparr has the entity and does not monitor it. */
export const WHISPARR_IN_WHISPARR_NOT_MONITORED = `Whisparr: ${STATE_UNMONITORED}`;

/** The same control's name once the connected instance monitors the entity. */
export const WHISPARR_MONITORED = `Whisparr: ${STATE_MONITORED}`;

/** The same control's name when the read answered a refusal, which states no monitored state. */
export const WHISPARR_STATUS_UNKNOWN = `Whisparr: ${STATE_STATUS_UNKNOWN}`;

/** The same control's name while no Whisparr is connected. */
export const WHISPARR_NOT_CONNECTED = "Whisparr: Not connected";

/** The same control's name when Cove holds no usable ID for the entity, so Whisparr was never asked. */
export const WHISPARR_NO_USABLE_ID = "Whisparr: No usable ID";

/** The label on the row that names a studio's scope, for an account that cannot change it. */
export const MONITOR_SCOPE_FACT = "Scope";

/** Each monitor scope as that row names it. */
export const MONITOR_SCOPE_VALUE: Record<MonitorScope, string> = {
  futureScenes: "New releases",
  allScenes: "All scenes",
};

/** Each monitor scope as it reads after "Monitored". */
const SCOPE_NAME: Record<MonitorScope, string> = {
  futureScenes: "new releases",
  allScenes: "all scenes",
};

/** The entity control's name once Whisparr monitors the entity, with the scope it monitors at. */
export function whisparrMonitoredName(scope: MonitorScope): string {
  return `${WHISPARR_MONITORED}, ${SCOPE_NAME[scope]}`;
}

/** The result line after a monitor scope was changed directly, with no job. */
export function monitoredScopeResult(scope: MonitorScope): string {
  return `${STATE_MONITORED}: ${SCOPE_NAME[scope]}.`;
}

/** The result line after an entity was unmonitored. */
export function stoppedMonitoringResult(noun: WhisparrEntityKind): string {
  return `Whisparr stopped monitoring this ${noun}.`;
}

/** A scope change on an entity Whisparr stopped monitoring after the menu read it. */
export function scopeNeedsMonitoring(noun: WhisparrEntityKind): string {
  return `Whisparr does not monitor this ${noun} now. Select the row again to monitor it.`;
}

/** The result line after Whisparr took a search for everything it monitors for one entity. */
export const SEARCHING_FOR_MONITORED_SCENES = "Whisparr is searching for the monitored scenes.";

/** An action on a studio or performer page that Whisparr declined. */
export const CHANGE_WAS_REFUSED =
  "Whisparr refused the change. The reason is in Whisparr's System → Log Files.";

/** The three secondary actions, named as the product names them everywhere it offers them. */
export const ACTION_ADD_ALL_MISSING = "Add my scenes";

/** @see ACTION_ADD_ALL_MISSING */
export const ACTION_REFLECT_OWNED = "Link my files";

/** @see ACTION_ADD_ALL_MISSING */
export const ACTION_SEARCH_ALL_MONITORED = "Search all monitored";

/** What Add my scenes does, stated on its row. */
export const ADD_MY_SCENES_DETAIL =
  "Adds and links your scenes that Whisparr does not have. Nothing is downloaded.";

/** What Link my files does, stated on its row. */
export const LINK_MY_FILES_DETAIL =
  "Tells Whisparr which of its scenes you have. Nothing is downloaded.";

/** What a Search all monitored row does, on every surface that offers it. */
export const SEARCH_ALL_MONITORED_DETAIL = "Whisparr searches now and downloads what it finds.";

/** Whisparr answered, and its answer does not say which metadata source it uses. */
export const METADATA_SOURCE_NOT_READ = "Cove could not read which metadata source Whisparr uses.";

/** The instance answered, and holds no such entry. */
export const INSTANCE_HOLDS_NO_SUCH_ENTRY = "This is no longer in Whisparr. Reload the page.";

/** The change was accepted, and the read taken straight after it does not report it. */
export const INSTANCE_DID_NOT_REPORT_THE_CHANGE =
  "Whisparr accepted the change but does not show it yet. Reload the page.";

/**
 * A chosen row and the selection it covers, heading its confirmation and its result. The scope and
 * search rows name the scenes.
 */
export function monitorSelectionTitle(
  row: "newReleases" | "allScenes" | "monitor" | "unmonitor" | "searchAllMonitored",
  count: number,
  kind: WhisparrEntityKind,
): string {
  const covered = counted(count, kind);
  switch (row) {
    case "newReleases":
      return `${SCOPE_FUTURE_SCENES} of ${covered}`;
    case "allScenes":
      return `${SCOPE_ALL_SCENES} of ${covered}`;
    case "searchAllMonitored":
      return `${ACTION_SEARCH_ALL_MONITORED} scenes of ${covered}`;
    default:
      return `${VERB_LABEL[row]} ${covered}`;
  }
}

/**
 * What the confirmation in front of the search states.
 *
 * @param count how many entities the choice covers
 * @param kind the kind of entity the choice covers
 */
export function searchAllMonitoredConfirmation(count: number, kind: WhisparrEntityKind): string {
  const covered = count === 1 ? `this ${kind}` : `these ${kind}s`;
  return `Whisparr searches for every scene it monitors for ${covered} and downloads what it finds. That can include better files for scenes you have.`;
}
