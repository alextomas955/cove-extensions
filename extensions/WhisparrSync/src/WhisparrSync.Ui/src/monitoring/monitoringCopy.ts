import type { MonitorScope, WhisparrEntityKind } from "../wire";
// The e2e specs load this module under Node, which resolves only an explicit extension.
import {
  DELETES_THE_OLD_FILE,
  MARKER_NOT_LINKED,
  STATE_MONITORED,
  STATE_NOT_ADDED,
  STATE_STATUS_UNKNOWN,
  STATE_UNMONITORED,
} from "../common/ui/copy.ts";

export const UNMONITOR_KEEPS_MONITORED_SCENES = "Scenes already monitored can still download.";

export const WHISPARR_NOT_MONITORED = `Whisparr: ${STATE_NOT_ADDED}`;

export const WHISPARR_IN_WHISPARR_NOT_MONITORED = `Whisparr: ${STATE_UNMONITORED}`;

export const WHISPARR_MONITORED = `Whisparr: ${STATE_MONITORED}`;

export const WHISPARR_STATUS_UNKNOWN = `Whisparr: ${STATE_STATUS_UNKNOWN}`;

export const WHISPARR_NOT_CONNECTED = "Whisparr: Not connected";

export const WHISPARR_NO_USABLE_ID = `Whisparr: ${MARKER_NOT_LINKED}`;

/** For an account that cannot change it. */
export const MONITOR_SCOPE_FACT = "Scope";

export const MONITOR_SCOPE_VALUE: Record<MonitorScope, string> = {
  futureScenes: "New releases",
  allScenes: "All scenes",
};

/** As it reads after "Monitored". */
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

export const UNMONITORED_RESULT = `${STATE_UNMONITORED}. ${UNMONITOR_KEEPS_MONITORED_SCENES}`;

export const ENTITY_PROFILE_USE = "Used for scenes Whisparr adds from now on.";

export const ENTITY_PROFILE_EXPLANATION = `${ENTITY_PROFILE_USE} Scenes already in Whisparr keep their profile.`;

/** @param name null where Cove did not read it */
export function entityProfileDetail(name: string | null): string {
  return name ?? "For scenes Whisparr adds from now on.";
}

export const SEARCHING_FOR_MONITORED_SCENES = "Whisparr is searching for the monitored scenes.";

export const ACTION_SEARCH_ALL_MONITORED = "Search all monitored";

export const SEARCH_ALL_MONITORED_DETAIL = "Whisparr searches now and downloads what it finds.";

export const SEARCH_NAME = "Search name";

/** @param name blank where the studio has none */
export function searchNameDetail(name: string): string {
  return name === "" ? "Not set" : name;
}

export const SEARCH_NAME_EXPLANATION =
  "If releases use a different name for this studio, a search may find nothing. Enter that name here.";

export const SEARCH_NAME_FIELD = "Name that releases use";

export const SEARCH_NAME_HELPER =
  "Whisparr searches with this name instead of the studio's own. Aliases are still used.";

export const SEARCH_NAME_NOT_VALID = "Type at least one letter or number.";

export const SEARCH_NAME_SAVE = "Save";

export const SEARCH_NAME_SAVING = "Saving…";

export const SEARCH_NAME_REMOVE = "Remove name";

export const SEARCH_NAME_REMOVING = "Removing…";

export function searchNameSaved(name: string): string {
  return `Search name saved: ${name}. To use it now, select ${ACTION_SEARCH_ALL_MONITORED}.`;
}

export const SEARCH_NAME_REMOVED =
  "Search name removed. Whisparr searches with the studio's own name again.";

export const SEARCH_NAME_NOT_SAVED = `Cove could not reach Whisparr, so the name was not saved. Check that Whisparr is running, then select ${SEARCH_NAME_SAVE} again.`;

export const SEARCH_NAME_NOT_REMOVED = `Cove could not reach Whisparr, so the name was not removed. Check that Whisparr is running, then select ${SEARCH_NAME_REMOVE} again.`;

export function searchAllMonitoredConfirmation(count: number, kind: WhisparrEntityKind): string {
  const covered = count === 1 ? `this ${kind}` : `these ${kind}s`;
  return `Whisparr searches for every scene it monitors for ${covered} and downloads what it finds. ${DELETES_THE_OLD_FILE}`;
}
