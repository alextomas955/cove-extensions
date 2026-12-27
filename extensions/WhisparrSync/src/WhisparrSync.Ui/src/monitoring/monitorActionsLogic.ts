import type { MonitorBulkVerb, MonitorScope, WhisparrEntityKind } from "../wire";
import {
  ALL_SCENES_DETAIL,
  allScenesConfirmation,
  NEW_RELEASES_ONLY_EXCLUDES_OLDER_SCENES,
  newReleasesConfirmation,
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
  LINK_MY_FILES_DETAIL,
  SEARCH_ALL_MONITORED_DETAIL,
  searchAllMonitoredConfirmation,
  UNMONITOR_KEEPS_MONITORED_SCENES,
} from "./monitoringCopy";

export type MonitorActionId =
  | "monitorNewReleases"
  | "monitorAllScenes"
  | "monitor"
  | "unmonitor"
  | "addMyScenes"
  | "linkFiles"
  | "searchAllMonitored";

export type MonitorActionRoute =
  "monitor" | "unmonitor" | "scope" | "search-all-monitored" | "link-files" | "add-my-scenes";

interface MonitorActionFacts {
  readonly label: string;
  readonly detail: string;
  readonly route: MonitorActionRoute;
  readonly scope: MonitorScope | null;
  readonly bulk: {
    readonly verb: MonitorBulkVerb;
    /** Given what the selection covers, such as "2 studios". */
    readonly title: (covered: string) => string;
  } | null;
  /** An action that starts downloads or that Cove cannot undo is confirmed. */
  readonly confirmation: ((count: number, kind: WhisparrEntityKind) => string) | null;
  /** True where it puts older scenes on Whisparr's exclusion list. */
  readonly cannotBeUndone: boolean;
}

/** In the order they render. */
export const MONITOR_ACTIONS: Record<MonitorActionId, MonitorActionFacts> = {
  monitorNewReleases: {
    label: SCOPE_FUTURE_SCENES,
    detail: NEW_RELEASES_ONLY_EXCLUDES_OLDER_SCENES,
    route: "monitor",
    scope: "futureScenes",
    bulk: { verb: "monitor", title: (covered) => `${SCOPE_FUTURE_SCENES} of ${covered}` },
    confirmation: newReleasesConfirmation,
    cannotBeUndone: true,
  },
  monitorAllScenes: {
    label: SCOPE_ALL_SCENES,
    detail: ALL_SCENES_DETAIL,
    route: "monitor",
    scope: "allScenes",
    bulk: { verb: "monitor", title: (covered) => `${SCOPE_ALL_SCENES} of ${covered}` },
    confirmation: allScenesConfirmation,
    cannotBeUndone: false,
  },
  monitor: {
    label: VERB_LABEL.monitor,
    detail: ALL_SCENES_DETAIL,
    route: "monitor",
    scope: null,
    bulk: { verb: "monitor", title: (covered) => `${VERB_LABEL.monitor} ${covered}` },
    confirmation: allScenesConfirmation,
    cannotBeUndone: false,
  },
  unmonitor: {
    label: VERB_LABEL.unmonitor,
    detail: UNMONITOR_KEEPS_MONITORED_SCENES,
    route: "unmonitor",
    scope: null,
    bulk: { verb: "unmonitor", title: (covered) => `${VERB_LABEL.unmonitor} ${covered}` },
    confirmation: null,
    cannotBeUndone: false,
  },
  addMyScenes: {
    label: ACTION_ADD_MY_SCENES,
    detail: ADD_MY_SCENES_DETAIL,
    route: "add-my-scenes",
    scope: null,
    bulk: null,
    confirmation: null,
    cannotBeUndone: false,
  },
  linkFiles: {
    label: ACTION_LINK_MY_FILES,
    detail: LINK_MY_FILES_DETAIL,
    route: "link-files",
    scope: null,
    bulk: null,
    confirmation: null,
    cannotBeUndone: false,
  },
  searchAllMonitored: {
    label: ACTION_SEARCH_ALL_MONITORED,
    detail: SEARCH_ALL_MONITORED_DETAIL,
    route: "search-all-monitored",
    scope: null,
    bulk: {
      verb: "searchAllMonitored",
      title: (covered) => `${ACTION_SEARCH_ALL_MONITORED} scenes of ${covered}`,
    },
    confirmation: searchAllMonitoredConfirmation,
    cannotBeUndone: false,
  },
};

/** Whisparr has no date gate for a performer, so monitoring one covers all its scenes. */
export const OFFERS_A_SCOPE_PAIR: Record<WhisparrEntityKind, boolean> = {
  studio: true,
  performer: false,
};

export function actionsFor(kind: WhisparrEntityKind): readonly MonitorActionId[] {
  return membersOf(MONITOR_ACTIONS).filter((id) =>
    OFFERS_A_SCOPE_PAIR[kind] ? id !== "monitor" : MONITOR_ACTIONS[id].scope === null,
  );
}

/**
 * On an unmonitored entity a scope is sent with the monitor route. On a monitored one it has its
 * own route, which leaves the monitored flag alone.
 */
export function routeFor(id: MonitorActionId, monitored: boolean): MonitorActionRoute {
  const { route, scope } = MONITOR_ACTIONS[id];
  return monitored && scope !== null ? "scope" : route;
}
