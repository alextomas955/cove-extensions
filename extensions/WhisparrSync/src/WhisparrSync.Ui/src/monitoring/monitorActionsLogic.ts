/**
 * What each action of the entity monitor menu and of a selection of studios or performers is
 * called, sends and asks before it is sent.
 *
 * Every row is labelled from the menu set rather than from the scene tab's, because the menu above
 * the rows is already headed with the product's name.
 */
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

/** One route an action is carried out at, off the entity's own base. */
export type MonitorActionRoute =
  "monitor" | "unmonitor" | "scope" | "search-all-monitored" | "link-files" | "add-my-scenes";

interface MonitorActionFacts {
  readonly label: string;
  /** What the action does that its name does not say. */
  readonly detail: string;
  /** The route for one entity. A scope of an entity already monitored has its own, see `routeFor`. */
  readonly route: MonitorActionRoute;
  /** The scope the request carries, or null where the action expresses none. */
  readonly scope: MonitorScope | null;
  /** How a selection carries it out, or null where the bulk route has no verb for it. */
  readonly bulk: {
    readonly verb: MonitorBulkVerb;
    /** Heads the confirmation and the result, given what the selection covers: "2 studios". */
    readonly title: (covered: string) => string;
  } | null;
  /**
   * What is confirmed before it is sent, given how many entities it covers, or null where the first
   * press sends it. An action that starts downloads or that Cove cannot undo is confirmed.
   */
  readonly confirmation: ((count: number, kind: WhisparrEntityKind) => string) | null;
  /** Whether Cove cannot undo it: it puts older scenes on the exclusion list. */
  readonly cannotBeUndone: boolean;
}

/** The actions, in the order they render. */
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

/**
 * Which kinds express a narrower scope, and so are offered the pair rather than one plain toggle.
 *
 * Total by type. A performer expresses no date gate, so monitoring one is All-Scenes behaviour and
 * a pair would offer a choice that does not exist.
 */
export const OFFERS_A_SCOPE_PAIR: Record<WhisparrEntityKind, boolean> = {
  studio: true,
  performer: false,
};

/** The actions that exist for an entity of `kind`, in the order they render. */
export function actionsFor(kind: WhisparrEntityKind): readonly MonitorActionId[] {
  return membersOf(MONITOR_ACTIONS).filter((id) =>
    OFFERS_A_SCOPE_PAIR[kind] ? id !== "monitor" : MONITOR_ACTIONS[id].scope === null,
  );
}

/**
 * The route `id` is carried out at.
 *
 * A scope is two different verbs depending on the state: on an unmonitored entity it is the monitor
 * gesture carrying that scope, and on a monitored one it changes the scope and leaves the flag
 * alone.
 *
 * @param monitored whether the connected instance already monitors the entity
 */
export function routeFor(id: MonitorActionId, monitored: boolean): MonitorActionRoute {
  const { route, scope } = MONITOR_ACTIONS[id];
  return monitored && scope !== null ? "scope" : route;
}
