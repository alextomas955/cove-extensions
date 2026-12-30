import type { MonitorBulkVerb, MonitorScope, WhisparrEntityKind } from "../wire";
import {
  ALL_SCENES_DETAIL,
  NEW_RELEASES_DETAIL,
  newReleasesConfirmation,
  QUALITY_PROFILE,
  SCOPE_ALL_SCENES,
  SCOPE_FUTURE_SCENES,
  VERB_LABEL,
} from "../common/ui/copy";
import { membersOf } from "../common/lib/membersOf";
import {
  ACTION_ADD_MY_SCENES,
  ACTION_LINK_MY_FILES,
  ACTION_SEARCH_ALL_MONITORED,
  ADD_MY_SCENES_DETAIL,
  entityProfileDetail,
  LINK_MY_FILES_DETAIL,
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
  | "addMyScenes"
  | "linkFiles"
  | "searchAllMonitored"
  | "searchName"
  | "qualityProfile";

export type MonitorActionRoute =
  | "monitor"
  | "unmonitor"
  | "search-all-monitored"
  | "link-files"
  | "add-my-scenes"
  | "search-name"
  | "quality-profile";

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
  unmonitor: {
    label: VERB_LABEL.unmonitor,
    detail: UNMONITOR_KEEPS_MONITORED_SCENES,
    route: "unmonitor",
    scope: null,
    bulk: { verb: "unmonitor", title: (covered) => `${VERB_LABEL.unmonitor} ${covered}` },
    confirmation: null,
  },
  addMyScenes: {
    label: ACTION_ADD_MY_SCENES,
    detail: ADD_MY_SCENES_DETAIL,
    route: "add-my-scenes",
    scope: null,
    bulk: null,
    confirmation: null,
  },
  linkFiles: {
    label: ACTION_LINK_MY_FILES,
    detail: LINK_MY_FILES_DETAIL,
    route: "link-files",
    scope: null,
    bulk: null,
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
  // It opens a dialog, and the name typed there is sent.
  searchName: {
    label: SEARCH_NAME,
    detail: searchNameDetail(""),
    route: "search-name",
    scope: null,
    bulk: null,
    confirmation: null,
  },
  // It opens the panel of profiles, and the choice there is sent.
  qualityProfile: {
    label: QUALITY_PROFILE,
    detail: entityProfileDetail(null),
    route: "quality-profile",
    scope: null,
    bulk: null,
    confirmation: null,
  },
};

export const ALL_ACTIONS: readonly MonitorActionId[] = membersOf(MONITOR_ACTIONS);
