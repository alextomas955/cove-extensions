import type { MonitorBulkVerb, MonitorScope, WhisparrEntityKind } from "../wire";
import {
  ALL_SCENES_DETAIL,
  allScenesConfirmation,
  NEW_RELEASES_DETAIL,
  newReleasesConfirmation,
  QUALITY_PROFILE,
  SCOPE_ALL_SCENES,
  SCOPE_FUTURE_SCENES,
  VERB_LABEL,
} from "../common/ui/copy";
import { membersOf } from "../common/lib/totalTableLogic";
import {
  ACTION_ADD_MY_SCENES,
  ACTION_LINK_MY_FILES,
  ACTION_SEARCH_ALL_MONITORED,
  ADD_MY_SCENES_DETAIL,
  entityProfileDetail,
  LINK_MY_FILES_DETAIL,
  SEARCH_ALL_MONITORED_DETAIL,
  searchAllMonitoredConfirmation,
  UNMONITOR_KEEPS_MONITORED_SCENES,
} from "./monitoringCopy";

export type MonitorActionId =
  | "monitorNewReleases"
  | "monitorAllScenes"
  | "unmonitor"
  | "addMyScenes"
  | "linkFiles"
  | "searchAllMonitored"
  | "qualityProfile";

export type MonitorActionRoute =
  | "monitor"
  | "unmonitor"
  | "scope"
  | "search-all-monitored"
  | "link-files"
  | "add-my-scenes"
  | "quality-profile";

interface MonitorActionFacts {
  readonly label: string;
  readonly detail: (kind: WhisparrEntityKind) => string;
  readonly route: MonitorActionRoute;
  readonly scope: MonitorScope | null;
  readonly bulk: {
    readonly verb: MonitorBulkVerb;
    /** Given what the selection covers, such as "2 studios". */
    readonly title: (covered: string) => string;
  } | null;
  /** An action that starts downloads or that Cove cannot undo is confirmed. */
  readonly confirmation:
    | ((
        count: number,
        kind: WhisparrEntityKind,
        /** The name of the metadata source. */
        source: string,
      ) => string)
    | null;
  /** The kind whose older scenes it puts on Whisparr's exclusion list. */
  readonly cannotBeUndoneFor: WhisparrEntityKind | null;
}

/** In the order they render. */
export const MONITOR_ACTIONS: Record<MonitorActionId, MonitorActionFacts> = {
  monitorNewReleases: {
    label: SCOPE_FUTURE_SCENES,
    detail: (kind) => NEW_RELEASES_DETAIL[kind],
    route: "monitor",
    scope: "futureScenes",
    bulk: { verb: "monitor", title: (covered) => `${SCOPE_FUTURE_SCENES} of ${covered}` },
    confirmation: newReleasesConfirmation,
    cannotBeUndoneFor: "studio",
  },
  monitorAllScenes: {
    label: SCOPE_ALL_SCENES,
    detail: () => ALL_SCENES_DETAIL,
    route: "monitor",
    scope: "allScenes",
    bulk: { verb: "monitor", title: (covered) => `${SCOPE_ALL_SCENES} of ${covered}` },
    confirmation: allScenesConfirmation,
    cannotBeUndoneFor: null,
  },
  unmonitor: {
    label: VERB_LABEL.unmonitor,
    detail: () => UNMONITOR_KEEPS_MONITORED_SCENES,
    route: "unmonitor",
    scope: null,
    bulk: { verb: "unmonitor", title: (covered) => `${VERB_LABEL.unmonitor} ${covered}` },
    confirmation: null,
    cannotBeUndoneFor: null,
  },
  addMyScenes: {
    label: ACTION_ADD_MY_SCENES,
    detail: () => ADD_MY_SCENES_DETAIL,
    route: "add-my-scenes",
    scope: null,
    bulk: null,
    confirmation: null,
    cannotBeUndoneFor: null,
  },
  linkFiles: {
    label: ACTION_LINK_MY_FILES,
    detail: () => LINK_MY_FILES_DETAIL,
    route: "link-files",
    scope: null,
    bulk: null,
    confirmation: null,
    cannotBeUndoneFor: null,
  },
  searchAllMonitored: {
    label: ACTION_SEARCH_ALL_MONITORED,
    detail: () => SEARCH_ALL_MONITORED_DETAIL,
    route: "search-all-monitored",
    scope: null,
    bulk: {
      verb: "searchAllMonitored",
      title: (covered) => `${ACTION_SEARCH_ALL_MONITORED} scenes of ${covered}`,
    },
    confirmation: searchAllMonitoredConfirmation,
    cannotBeUndoneFor: null,
  },
  // It opens the panel of profiles, and the choice there is sent.
  qualityProfile: {
    label: QUALITY_PROFILE,
    detail: () => entityProfileDetail(null),
    route: "quality-profile",
    scope: null,
    bulk: null,
    confirmation: null,
    cannotBeUndoneFor: null,
  },
};

export const ALL_ACTIONS: readonly MonitorActionId[] = membersOf(MONITOR_ACTIONS);

/**
 * On an unmonitored entity a scope is sent with the monitor route. On a monitored studio it has its
 * own route, which leaves the monitored flag alone.
 */
export function routeFor(
  id: MonitorActionId,
  kind: WhisparrEntityKind,
  monitored: boolean,
): MonitorActionRoute {
  const { route, scope } = MONITOR_ACTIONS[id];
  return kind === "studio" && monitored && scope !== null ? "scope" : route;
}
