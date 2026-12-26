/**
 * Pure rules for the entity monitor menu: which items exist at all, which of them can be pressed,
 * and what each one is called.
 *
 * Every row is labelled from the menu set rather than from the scene tab's, because the menu above
 * the rows is already headed with the product's name.
 */
import type {
  EntityMonitoringView,
  MonitorScope,
  WhisparrEntityKind,
  WhisparrEntityState,
} from "../wire";
import {
  ALL_SCENES_DETAIL,
  allScenesConfirmation,
  CHANGE_NEEDS_CONFIGURE_PERMISSION,
  newReleasesConfirmation,
  NEW_RELEASES_ONLY_EXCLUDES_OLDER_SCENES,
  SCOPE_ALL_SCENES,
  SCOPE_FUTURE_SCENES,
  statusNotRead,
  STATUS_NEEDS_VIDEOS_VIEW,
  VERB_LABEL,
  WAITING_FOR_WHISPARR,
} from "../common/ui/copy";
import {
  ACTION_ADD_ALL_MISSING,
  ADD_MY_SCENES_DETAIL,
  ACTION_REFLECT_OWNED,
  ACTION_SEARCH_ALL_MONITORED,
  LINK_MY_FILES_DETAIL,
  UNMONITOR_KEEPS_MONITORED_SCENES,
  SEARCH_ALL_MONITORED_DETAIL,
  searchAllMonitoredConfirmation,
} from "./monitoringCopy";
import { describeMonitorRefusal } from "./monitorRefusalLogic";
import { keyRefusedSentence, type SetupState } from "../common/lib/setupLogic";
import { membersOf } from "../common/lib/totalTableLogic";

/**
 * The items that appear only once Whisparr has the entity.
 *
 * An action added here has to be classified in every table keyed by this type before the build
 * passes.
 */
export type SecondaryAction = "addAllMissing" | "reflectOwned" | "searchAllMonitored";

/**
 * What every row carries, however it is pressed.
 *
 * The reason is the only representation of whether the row can be pressed: a reason disables it and
 * an absent reason enables it. There is no second boolean, so a row that is dimmed with nothing to
 * hear cannot be expressed.
 */
interface MenuItemFace {
  readonly label: string;
  /** The one sentence saying why it cannot be pressed, or null when it can. */
  readonly reason: string | null;
  /** What the item does that its name does not say, or null where the name says it all. */
  readonly detail: string | null;
}

/** Which row an item is, apart from how it reads. The menu and the selection overlay share it. */
export type MenuRow =
  | { readonly item: "scope"; readonly scope: MonitorScope }
  | { readonly item: "monitor" }
  | { readonly item: "unmonitor" }
  | { readonly item: "secondary"; readonly action: SecondaryAction };

/** One item the menu offers. */
export type MonitorMenuItem =
  | (MenuItemFace & {
      readonly item: "scope";
      readonly scope: MonitorScope;
      /** Null while the entity is not monitored, when the scopes are two ways to start. */
      readonly selected: boolean | null;
    })
  | (MenuItemFace & { readonly item: "monitor" })
  | (MenuItemFace & { readonly item: "unmonitor" })
  | (MenuItemFace & { readonly item: "secondary"; readonly action: SecondaryAction });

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
export function readFailedMenu(kind: SelectableKind, refused: boolean): MonitorMenu {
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

/**
 * The kinds Whisparr can monitor. It holds no entry for a tag, so no tag page mounts the menu and a
 * selection of tags is offered nothing.
 */
export type SelectableKind = Exclude<WhisparrEntityKind, "tag">;

/**
 * Which kinds express a narrower scope, and so are offered the pair rather than one plain toggle.
 *
 * Total by type. A performer expresses no date gate, so monitoring one is All-Scenes behaviour and
 * a pair would offer a choice that does not exist.
 */
export const OFFERS_A_SCOPE_PAIR: Record<SelectableKind, boolean> = {
  studio: true,
  performer: false,
};

/** What each secondary action is called. */
export const SECONDARY_LABEL: Record<SecondaryAction, string> = {
  addAllMissing: ACTION_ADD_ALL_MISSING,
  reflectOwned: ACTION_REFLECT_OWNED,
  searchAllMonitored: ACTION_SEARCH_ALL_MONITORED,
};

// The two that both read as "put what I own into Whisparr" say which they are.
export const SECONDARY_DETAIL: Record<SecondaryAction, string | null> = {
  addAllMissing: ADD_MY_SCENES_DETAIL,
  reflectOwned: LINK_MY_FILES_DETAIL,
  searchAllMonitored: SEARCH_ALL_MONITORED_DETAIL,
};

/** One route an action is carried out at, off the entity's own base. */
export type MonitorActionRoute =
  "monitor" | "unmonitor" | "scope" | "search-all-monitored" | "reflect-owned" | "add-all-missing";

/** Which route each secondary action is served at. Total by type. */
const SECONDARY_ACTION_ROUTES: Record<SecondaryAction, MonitorActionRoute> = {
  addAllMissing: "add-all-missing",
  reflectOwned: "reflect-owned",
  searchAllMonitored: "search-all-monitored",
};

export const SCOPE_LABEL: Record<MonitorScope, string> = {
  futureScenes: SCOPE_FUTURE_SCENES,
  allScenes: SCOPE_ALL_SCENES,
};

export const SCOPE_DETAIL: Record<MonitorScope, string> = {
  futureScenes: NEW_RELEASES_ONLY_EXCLUDES_OLDER_SCENES,
  allScenes: ALL_SCENES_DETAIL,
};

/**
 * The scopes, in the order they render.
 *
 * The order is the label table's own rather than derived from the state: a varying order puts the
 * cheap option under the cursor sometimes and the expensive one others.
 */
export const SCOPE_ORDER: readonly MonitorScope[] = membersOf(SCOPE_LABEL);

/** The secondary actions, in the order they render. */
export const SECONDARY_ACTIONS: readonly SecondaryAction[] = membersOf(SECONDARY_LABEL);

/**
 * Whether pressing `item` asks Whisparr for the whole back catalogue.
 *
 * True of the wider scope row, and of the standalone monitor row, which is what a kind expressing no
 * scope pair is offered and covers the back catalogue with no scope to name.
 */
function addsTheBackCatalogue(item: MenuRow): boolean {
  return item.item === "monitor" || (item.item === "scope" && item.scope === "allScenes");
}

/**
 * What the confirmation in front of `item` states, or null where it is sent on the first press.
 *
 * Every row confirmed here starts downloads or cannot be undone from Cove: the wider scope asks for
 * a whole back catalogue, the narrower one adds studios and excludes their older scenes, and the
 * search downloads. Unmonitor is the undo, so it is not confirmed.
 *
 * @param count how many entities the choice covers
 * @param kind the kind of entity the choice covers
 */
export function monitorConfirmation(
  item: MenuRow,
  count: number,
  kind: SelectableKind,
): string | null {
  if (addsTheBackCatalogue(item)) return allScenesConfirmation(count, kind);
  if (item.item === "scope") return newReleasesConfirmation(count);
  if (item.item === "secondary" && item.action === "searchAllMonitored") {
    return searchAllMonitoredConfirmation(count, kind);
  }
  return null;
}

/** Whether `item` does something Cove cannot undo: it puts older scenes on the exclusion list. */
export function cannotBeUndone(item: MenuRow): boolean {
  return item.item === "scope" && item.scope === "futureScenes";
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
  view: EntityMonitoringView & { kind: SelectableKind },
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
  const face = (label: string, detail: string | null) => ({ label, reason: blocked, detail });

  // The same two rows mean two different things. On an unmonitored entity they are the monitor
  // gesture. On a monitored entity they report what Whisparr holds, so an answer that named no
  // scope must leave every row unmarked.
  const offersAScopePair = OFFERS_A_SCOPE_PAIR[view.kind];
  const scopes: MonitorMenuItem[] = offersAScopePair
    ? SCOPE_ORDER.map((scope) => ({
        ...face(SCOPE_LABEL[scope], SCOPE_DETAIL[scope]),
        item: "scope" as const,
        scope,
        selected: view.monitored ? scope === view.scope : null,
      }))
    : [];

  const monitor: MonitorMenuItem[] =
    scopes.length === 0 && !view.monitored
      ? [{ ...face(VERB_LABEL.monitor, ALL_SCENES_DETAIL), item: "monitor" }]
      : [];

  const unmonitor: MonitorMenuItem[] = view.monitored
    ? [{ ...face(VERB_LABEL.unmonitor, UNMONITOR_KEEPS_MONITORED_SCENES), item: "unmonitor" }]
    : [];

  const secondary: MonitorMenuItem[] =
    view.present === true
      ? SECONDARY_ACTIONS.map((action) => ({
          ...face(SECONDARY_LABEL[action], SECONDARY_DETAIL[action]),
          item: "secondary" as const,
          action,
        }))
      : [];

  return {
    reason:
      setup.kind === "ready"
        ? null
        : { kind: setup.kind === "checking" ? "busy" : "problem", sentence: setup.sentence },
    items: [...scopes, ...monitor, ...unmonitor, ...secondary],
    offersReadAgain: false,
  };
}

/**
 * The route `item` is carried out at.
 *
 * A scope row is two different verbs depending on the state: on an unmonitored entity it is the
 * monitor gesture carrying that scope, and on a monitored one it changes the scope and leaves the
 * flag alone.
 *
 * @param item the menu item pressed
 * @param monitored whether the connected instance already monitors the entity
 */
export function routeFor(item: MonitorMenuItem, monitored: boolean): MonitorActionRoute {
  switch (item.item) {
    case "monitor":
      return "monitor";
    case "unmonitor":
      return "unmonitor";
    case "scope":
      return monitored ? "scope" : "monitor";
    default:
      return SECONDARY_ACTION_ROUTES[item.action];
  }
}

/**
 * A stable key for one item, so two secondary actions are not the same row.
 *
 * Its own union type rather than a bare string, so a table keyed by it is total and an item added
 * later fails the build rather than drawing a row with no glyph.
 */
export type MonitorMenuItemKey =
  `scope:${MonitorScope}` | "monitor" | "unmonitor" | `secondary:${SecondaryAction}`;

export function monitorMenuItemKey(item: MenuRow): MonitorMenuItemKey {
  switch (item.item) {
    case "scope":
      return `scope:${item.scope}`;
    case "secondary":
      return `secondary:${item.action}`;
    default:
      return item.item;
  }
}
