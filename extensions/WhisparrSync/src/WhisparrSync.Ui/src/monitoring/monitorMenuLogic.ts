import type {
  EntityMonitoringView,
  RefusalKind,
  WhisparrEntityKind,
  WhisparrEntityState,
} from "../wire";
import {
  CHANGE_NEEDS_CONFIGURE_PERMISSION,
  statusNotRead,
  STATUS_NEEDS_VIDEOS_VIEW,
  WAITING_FOR_WHISPARR,
} from "../common/ui/copy";
import { describeRefusal } from "../common/lib/refusalLogic";
import { keyRefusedSentence, type SetupState } from "../common/lib/setupLogic";
import { ALL_ACTIONS, MONITOR_ACTIONS, type MonitorActionId } from "./monitorActionsLogic";

export interface MonitorMenuItem {
  readonly id: MonitorActionId;
  /** Why it cannot be pressed, or null when it can. */
  readonly reason: string | null;
  /** Absent on an item with no scope, and while the entity is not monitored. */
  readonly selected?: boolean;
}

export interface MenuReason {
  readonly kind: "problem" | "busy" | "permission";
  readonly sentence: string;
}

export interface MonitorMenu {
  readonly reason: MenuReason | null;
  readonly items: readonly MonitorMenuItem[];
  readonly offersReadAgain: boolean;
}

/**
 * @param refused whether Cove refused the read for want of permission, which a new read would meet
 * again
 */
export function readFailedMenu(kind: WhisparrEntityKind, refused: boolean): MonitorMenu {
  return {
    reason: refused
      ? { kind: "permission", sentence: STATUS_NEEDS_VIDEOS_VIEW }
      : { kind: "problem", sentence: statusNotRead(kind) },
    items: [],
    offersReadAgain: !refused,
  };
}

/** @returns null where nobody asked Whisparr */
export function menuState(
  view: EntityMonitoringView | null,
  readFailed: boolean,
): WhisparrEntityState | null {
  if (view === null) return readFailed ? "statusUnknown" : null;
  switch (view.refusal.kind) {
    case "none":
      break;
    case "notConfigured":
    case "callerMayNotReachThisEntity":
    case "noIdentityInThisNamespace":
    case "severalIdentitiesInThisNamespace":
      return null;
    default:
      return "statusUnknown";
  }
  if (view.monitored) return "monitored";
  return view.present === true ? "unmonitored" : "notAdded";
}

function refusedMenu(refusal: RefusalKind, sentence: string, setup: SetupState): MonitorMenu {
  const keyRefused = refusal === "instanceRefused" ? keyRefusedSentence(setup) : null;
  return {
    reason: {
      kind: refusal === "callerMayNotReachThisEntity" ? "permission" : "problem",
      sentence: keyRefused ?? sentence,
    },
    items: [],
    // Every other refusal answers the same way when asked again.
    offersReadAgain:
      refusal === "didNotReachWhisparr" || (refusal === "instanceRefused" && keyRefused === null),
  };
}

function isOffered(
  id: MonitorActionId,
  view: EntityMonitoringView,
  newReleasesUnderWay: boolean,
): boolean {
  switch (id) {
    case "monitorNewReleases":
    case "monitorAllScenes":
      return true;
    case "unmonitor":
      return view.monitored || newReleasesUnderWay;
    case "addMyScenes":
    case "linkFiles":
    case "searchAllMonitored":
    case "qualityProfile":
      return view.present === true;
  }
}

/**
 * @param setup its reason outranks an action in flight, which clears on its own
 * @param canChange false for an account that cannot change Whisparr, which is offered no item
 * @param newReleasesUnderWay a job will monitor the performer, which Unmonitor prevents
 */
export function monitorMenu(
  view: EntityMonitoringView,
  inFlight: boolean,
  setup: SetupState,
  canChange: boolean,
  newReleasesUnderWay: boolean,
): MonitorMenu {
  // What Whisparr has for the entity is unknown, so no item can be offered against it.
  const refused = describeRefusal(view.refusal, view, "read");
  if (refused !== null) return refusedMenu(view.refusal.kind, refused, setup);

  if (!canChange) {
    return {
      reason: { kind: "permission", sentence: CHANGE_NEEDS_CONFIGURE_PERMISSION },
      items: [],
      offersReadAgain: false,
    };
  }

  const blocked = setup.sentence ?? (inFlight ? WAITING_FOR_WHISPARR : null);
  const items = ALL_ACTIONS.filter((id) => isOffered(id, view, newReleasesUnderWay)).map(
    (id): MonitorMenuItem => {
      const { scope } = MONITOR_ACTIONS[id];
      return view.monitored && scope !== null
        ? { id, reason: blocked, selected: scope === view.scope }
        : { id, reason: blocked };
    },
  );

  return {
    reason:
      setup.kind === "ready"
        ? null
        : { kind: setup.kind === "checking" ? "busy" : "problem", sentence: setup.sentence },
    items,
    offersReadAgain: false,
  };
}
