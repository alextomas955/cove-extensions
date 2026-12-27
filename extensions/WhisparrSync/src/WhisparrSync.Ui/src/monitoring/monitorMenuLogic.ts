/** Pure rules for the entity monitor menu: which items it offers and which of them can be pressed. */
import type { EntityMonitoringView, WhisparrEntityKind, WhisparrEntityState } from "../wire";
import {
  CHANGE_NEEDS_CONFIGURE_PERMISSION,
  statusNotRead,
  STATUS_NEEDS_VIDEOS_VIEW,
  WAITING_FOR_WHISPARR,
} from "../common/ui/copy";
import { describeMonitorRefusal } from "../common/lib/monitorRefusalLogic";
import { keyRefusedSentence, type SetupState } from "../common/lib/setupLogic";
import { actionsFor, MONITOR_ACTIONS, type MonitorActionId } from "./monitorActionsLogic";

/** One item the menu offers. `MONITOR_ACTIONS` holds what it is called and does. */
export interface MonitorMenuItem {
  readonly id: MonitorActionId;
  /**
   * The one sentence saying why it cannot be pressed, or null when it can. There is no second
   * boolean, so a row that is dimmed with nothing to hear cannot be expressed.
   */
  readonly reason: string | null;
  /**
   * Whether Whisparr monitors the entity at this item's scope. Absent on an item with no scope, and
   * while the entity is not monitored, when the scopes are two ways to start.
   */
  readonly selected?: boolean;
}

/** Why the menu offers less than it could, and how strongly it is said. */
export interface MenuReason {
  /** A problem to fix, a wait that ends by itself, or a permission the account does not have. */
  readonly kind: "problem" | "busy" | "permission";
  readonly sentence: string;
}

/** What the control offers for one entity. */
export interface MonitorMenu {
  /** The one reason to state in the menu, or null when there is nothing to say. */
  readonly reason: MenuReason | null;
  readonly items: readonly MonitorMenuItem[];
  /** Whether a new read of the entity can answer differently, so the menu offers one. */
  readonly offersReadAgain: boolean;
}

/**
 * The menu while the entity's own read has failed: the failure stated, and only the control that
 * reads it again.
 *
 * @param refused whether Cove refused the read for want of permission, which a new read would meet
 * again, so nothing reads it again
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

/**
 * What Whisparr has for the entity, or null where nobody asked it.
 *
 * @param view the last answer, or null before any read has answered
 * @param readFailed whether the read failed with no answer before it
 */
export function menuState(
  view: EntityMonitoringView | null,
  readFailed: boolean,
): WhisparrEntityState | null {
  if (view === null) return readFailed ? "statusUnknown" : null;
  switch (view.refusal) {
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

function refusedMenu(
  refusal: EntityMonitoringView["refusal"],
  sentence: string,
  setup: SetupState,
): MonitorMenu {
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

/** Whether an entity in the state `view` reports is offered `id`. */
function isOffered(id: MonitorActionId, view: EntityMonitoringView): boolean {
  switch (id) {
    case "monitorNewReleases":
    case "monitorAllScenes":
      return true;
    case "monitor":
      return !view.monitored;
    case "unmonitor":
      return view.monitored;
    case "addMyScenes":
    case "linkFiles":
    case "searchAllMonitored":
      return view.present === true;
  }
}

/**
 * The menu for one entity.
 *
 * @param view what the entity's own mount read answered
 * @param inFlight whether a monitor action for this entity is still on its way, which disables every
 * item so two cannot be in flight for one entity
 * @param setup what the setup says of an action. Its reason outranks the in-flight one, which
 * clears on its own.
 * @param canChange false for an account that cannot change Whisparr, which is offered no item
 */
export function monitorMenu(
  view: EntityMonitoringView,
  inFlight: boolean,
  setup: SetupState,
  canChange: boolean,
): MonitorMenu {
  // The server's kind chooses the sentence. What Whisparr has for the entity is then unknown, so no
  // item can be offered against it.
  const refused = describeMonitorRefusal(view, view, "read");
  if (refused !== null) return refusedMenu(view.refusal, refused, setup);

  if (!canChange) {
    return {
      reason: { kind: "permission", sentence: CHANGE_NEEDS_CONFIGURE_PERMISSION },
      items: [],
      offersReadAgain: false,
    };
  }

  const blocked = setup.sentence ?? (inFlight ? WAITING_FOR_WHISPARR : null);
  const items = actionsFor(view.kind)
    .filter((id) => isOffered(id, view))
    .map((id): MonitorMenuItem => {
      const { scope } = MONITOR_ACTIONS[id];
      return view.monitored && scope !== null
        ? { id, reason: blocked, selected: scope === view.scope }
        : { id, reason: blocked };
    });

  return {
    reason:
      setup.kind === "ready"
        ? null
        : { kind: setup.kind === "checking" ? "busy" : "problem", sentence: setup.sentence },
    items,
    offersReadAgain: false,
  };
}
