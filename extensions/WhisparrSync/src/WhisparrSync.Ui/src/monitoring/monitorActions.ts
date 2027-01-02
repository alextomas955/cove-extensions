import type { MonitorBulkVerb, MonitorScope, WhisparrEntityKind } from "../wire";
import {
  ALL_SCENES_DETAIL,
  NEW_RELEASES_DETAIL,
  newReleasesConfirmation,
  QUALITY_PROFILE,
  SCOPE_ALL_SCENES,
  SCOPE_FUTURE_SCENES,
  SYNC_MY_SCENES_DETAIL,
  VERB_LABEL,
} from "../common/ui/copy";
import { membersOf } from "../common/lib/membersOf";
import {
  ACTION_SEARCH_ALL_MONITORED,
  entityProfileDetail,
  SEARCH_ALL_MONITORED_DETAIL,
  SEARCH_NAME,
  searchAllMonitoredConfirmation,
  searchNameDetail,
  UNMONITOR_KEEPS_MONITORED_SCENES,
} from "./monitoringCopy";

export type MonitorActionId =
  | "monitorNewReleases"
  | "monitorAllScenes"
  | "unmonitor"
  | "syncScenes"
  | "searchAllMonitored"
  | "searchName"
  | "qualityProfile";

export type MonitorActionRoute =
  | "monitor"
  | "unmonitor"
  | "search-all-monitored"
  | "sync-scenes"
  | "search-name"
  | "quality-profile";

interface MonitorActionFacts {
  readonly label: string;
  readonly detail: string;
  readonly startsGroup?: true;
  readonly route: MonitorActionRoute;
  readonly scope: MonitorScope | null;
  readonly bulk: {
    readonly verb: MonitorBulkVerb;
    /** Given what the selection covers, such as "2 studios". */
    readonly title: (covered: string) => string;
  } | null;
  /** An action that starts downloads is confirmed. */
  readonly confirmation: ((count: number, kind: WhisparrEntityKind) => string) | null;
}

/** In the order they render. */
export const MONITOR_ACTIONS: Record<MonitorActionId, MonitorActionFacts> = {
  monitorNewReleases: {
    label: SCOPE_FUTURE_SCENES,
    detail: NEW_RELEASES_DETAIL,
    route: "monitor",
    scope: "futureScenes",
    bulk: { verb: "monitor", title: (covered) => `${SCOPE_FUTURE_SCENES} of ${covered}` },
    confirmation: newReleasesConfirmation,
  },
  monitorAllScenes: {
    label: SCOPE_ALL_SCENES,
    detail: ALL_SCENES_DETAIL,
    route: "monitor",
    scope: "allScenes",
    bulk: { verb: "monitor", title: (covered) => `${SCOPE_ALL_SCENES} of ${covered}` },
    // AllScenesConfirm asks instead, because its text counts the scenes.
    confirmation: null,
  },
  syncScenes: {
    label: VERB_LABEL.sync,
    detail: SYNC_MY_SCENES_DETAIL,
    startsGroup: true,
    route: "sync-scenes",
    scope: null,
    bulk: { verb: "syncScenes", title: (covered) => `${VERB_LABEL.sync} of ${covered}` },
    confirmation: null,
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
  },
  // It opens the panel of profiles, and the choice there is sent.
  qualityProfile: {
    label: QUALITY_PROFILE,
    detail: entityProfileDetail(null),
    startsGroup: true,
    route: "quality-profile",
    scope: null,
    bulk: null,
    confirmation: null,
  },
  // It opens a dialog, and the name typed there is sent.
  searchName: {
    label: SEARCH_NAME,
    detail: searchNameDetail(""),
    route: "search-name",
    scope: null,
    bulk: null,
    confirmation: null,
  },
  unmonitor: {
    label: VERB_LABEL.unmonitor,
    detail: UNMONITOR_KEEPS_MONITORED_SCENES,
    startsGroup: true,
    route: "unmonitor",
    scope: null,
    bulk: { verb: "unmonitor", title: (covered) => `${VERB_LABEL.unmonitor} ${covered}` },
    confirmation: null,
  },
};

export const ALL_ACTIONS: readonly MonitorActionId[] = membersOf(MONITOR_ACTIONS);
