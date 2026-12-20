/**
 * Pure rules for the entity monitor menu: which items exist at all, which of them can be pressed,
 * and what each one is called.
 *
 * Every row is labelled from the menu set rather than from the scene tab's, because the menu above
 * the rows is already headed with the product's name.
 */
import type {
  EntityMonitoringView,
  MonitorBulkVerb,
  MonitorRefusalKind,
  MonitorScope,
  WhisparrEntityKind,
} from "../wire";
import {
  ACTION_ADD_ALL_MISSING,
  ACTION_DID_NOT_REACH_WHISPARR,
  ADD_MY_SCENES_DETAIL,
  ALL_SCENES_DETAIL,
  allScenesConfirmation,
  ACTION_REFLECT_OWNED,
  ACTION_SEARCH_ALL_MONITORED,
  COULD_NOT_REACH_WHISPARR,
  INSTANCE_ANSWER_WAS_TOO_LARGE_TO_READ,
  INSTANCE_DID_NOT_REPORT_THE_CHANGE,
  INSTANCE_HOLDS_NO_SUCH_ENTRY,
  INSTANCE_OFFERS_NO_QUALITY_PROFILE,
  INSTANCE_OFFERS_NO_ROOT_FOLDER,
  INSTANCE_REFUSED,
  LINK_MY_FILES_DETAIL,
  monitoredScopeResult,
  UNMONITOR_KEEPS_MONITORED_SCENES,
  NO_AGREED_ROOT_FOR_THIS_ENTITY,
  callerMayNotRead,
  callerMayNotReach,
  newReleasesConfirmation,
  noLinkFromTheInstanceSource,
  NO_INSTANCE_CONNECTED,
  notMonitoredReason,
  NEW_RELEASES_ONLY_EXCLUDES_OLDER_SCENES,
  SEARCH_ALL_MONITORED_DETAIL,
  RUN_DID_NOT_FINISH,
  RUN_FINISHED,
  RUN_STARTED,
  SCOPE_ALL_SCENES,
  SCOPE_FUTURE_SCENES,
  searchAllMonitoredConfirmation,
  severalLinksFromTheInstanceSource,
  statusNotRead,
  STATUS_NEEDS_VIDEOS_VIEW,
  TRY_AGAIN,
  VERB_LABEL,
  WAITING_FOR_WHISPARR,
} from "../common/ui/copy";
import { membersOf } from "../common/lib/totalTableLogic";

/** A scope a caller can actually choose. The wire type admits null, which is "take the default". */
export type MonitorScopeChoice = NonNullable<MonitorScope>;

/**
 * The items that appear only once the entity is monitored.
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
export interface MenuItemFace {
  readonly label: string;
  /** The one sentence saying why it cannot be pressed, or null when it can. */
  readonly reason: string | null;
  /** What the item does that its name does not say, or null where the name says it all. */
  readonly detail: string | null;
}

/** Which row an item is, apart from how it reads. The menu and the selection overlay share it. */
export type MenuRow =
  | { readonly item: "scope"; readonly scope: MonitorScopeChoice }
  | { readonly item: "monitor" }
  | { readonly item: "unmonitor" }
  | { readonly item: "secondary"; readonly action: SecondaryAction };

/** One item the menu offers. */
export type MonitorMenuItem =
  | (MenuItemFace & {
      readonly item: "scope";
      readonly scope: MonitorScopeChoice;
      readonly selected: boolean;
    })
  | (MenuItemFace & { readonly item: "monitor" })
  | (MenuItemFace & { readonly item: "unmonitor" })
  | (MenuItemFace & { readonly item: "secondary"; readonly action: SecondaryAction });

/** What the control offers for one entity. */
export interface MonitorMenu {
  /** The one sentence to state in the menu, or null when there is nothing to say. */
  readonly reason: string | null;
  readonly items: readonly MonitorMenuItem[];
  /** The row that reads the entity again, or null where a new read would answer the same way. */
  readonly readAgain: MenuItemFace | null;
}

/**
 * The menu while the entity's own read has failed: the failure stated, and only the row that reads
 * it again.
 *
 * @param reading whether that read is already on its way again
 * @param refused whether Cove refused the read for want of permission, which a new read would meet
 * again, so no row reads it again
 */
export function readFailedMenu(
  kind: SelectableKind,
  reading: boolean,
  refused: boolean,
): MonitorMenu {
  if (refused) return { reason: STATUS_NEEDS_VIDEOS_VIEW, items: [], readAgain: null };
  return {
    reason: statusNotRead(kind),
    items: [],
    readAgain: { label: TRY_AGAIN, reason: reading ? WAITING_FOR_WHISPARR : null, detail: null },
  };
}

/** How one refusal kind reads, and whether it leaves anything to offer. */
interface MonitorRefusal {
  /** The specified sentence, or null where nothing was refused. */
  readonly sentence: string | null;
  /**
   * Whether the entity cannot be monitored here at all, so the menu offers no row and states only
   * the sentence. A refusal that was one attempt failing keeps the rows, because emptying the menu
   * would take away the retry.
   */
  readonly leavesNothingToOffer: boolean;
}

/**
 * Every refusal kind the server can answer.
 *
 * Total by type, so a kind added to the wire enum fails this build. One sentence per kind and never
 * two combined: the server has already chosen which reason the reader gets.
 */
const REFUSALS: Record<MonitorRefusalKind, MonitorRefusal> = {
  none: { sentence: null, leavesNothingToOffer: false },
  notConfigured: { sentence: NO_INSTANCE_CONNECTED, leavesNothingToOffer: true },
  // These three are stated against the entity and the source its answer named, by
  // describeMonitorRefusal, so the table holds no sentence for them.
  callerMayNotReachThisEntity: { sentence: null, leavesNothingToOffer: true },
  noIdentityInThisNamespace: { sentence: null, leavesNothingToOffer: true },
  severalIdentitiesInThisNamespace: { sentence: null, leavesNothingToOffer: true },
  noQualityProfile: { sentence: INSTANCE_OFFERS_NO_QUALITY_PROFILE, leavesNothingToOffer: false },
  noRootFolder: { sentence: INSTANCE_OFFERS_NO_ROOT_FOLDER, leavesNothingToOffer: false },
  noAgreedRootForThisEntity: {
    sentence: NO_AGREED_ROOT_FOR_THIS_ENTITY,
    leavesNothingToOffer: false,
  },
  // Whether the entity is monitored is unknown, so no row can be offered against it.
  didNotReachWhisparr: { sentence: COULD_NOT_REACH_WHISPARR, leavesNothingToOffer: true },
  instanceRefused: { sentence: INSTANCE_REFUSED, leavesNothingToOffer: false },
  answerTooLargeToRead: {
    sentence: INSTANCE_ANSWER_WAS_TOO_LARGE_TO_READ,
    leavesNothingToOffer: false,
  },
  instanceHoldsNoSuchEntity: {
    sentence: INSTANCE_HOLDS_NO_SUCH_ENTRY,
    leavesNothingToOffer: false,
  },
  instanceDidNotReportTheChange: {
    sentence: INSTANCE_DID_NOT_REPORT_THE_CHANGE,
    leavesNothingToOffer: false,
  },
};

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
const OFFERS_A_SCOPE_PAIR: Record<SelectableKind, boolean> = {
  studio: true,
  performer: false,
};

/** What each secondary action is called. */
const SECONDARY_LABEL: Record<SecondaryAction, string> = {
  addAllMissing: ACTION_ADD_ALL_MISSING,
  reflectOwned: ACTION_REFLECT_OWNED,
  searchAllMonitored: ACTION_SEARCH_ALL_MONITORED,
};

// The two that both read as "put what I own into Whisparr" say which they are.
const SECONDARY_DETAIL: Record<SecondaryAction, string | null> = {
  addAllMissing: ADD_MY_SCENES_DETAIL,
  reflectOwned: LINK_MY_FILES_DETAIL,
  searchAllMonitored: SEARCH_ALL_MONITORED_DETAIL,
};

// Only reached for an entity not yet monitored.
const MONITOR_ROUTE = "monitor";

const UNMONITOR_ROUTE = "unmonitor";

// Changing the scope of something already monitored, which is not the monitor verb.
const SCOPE_ROUTE = "scope";

const ADD_ALL_MISSING_ROUTE = "add-all-missing";

const REFLECT_OWNED_ROUTE = "reflect-owned";

// The one verb here that makes the instance go and download.
const SEARCH_ALL_MONITORED_ROUTE = "search-all-monitored";

/** One route an action is carried out at. */
export type MonitorActionRoute =
  | typeof MONITOR_ROUTE
  | typeof UNMONITOR_ROUTE
  | typeof SCOPE_ROUTE
  | typeof SEARCH_ALL_MONITORED_ROUTE
  | typeof REFLECT_OWNED_ROUTE
  | typeof ADD_ALL_MISSING_ROUTE;

/**
 * What the control reads off any of those routes' answers. A route that starts a background run
 * names it, and a route that carries the action out before answering names none.
 */
export interface MonitorActionAnswer {
  readonly refusal: MonitorRefusalKind;
  readonly jobId?: string | null;
  /** Answered by the routes that change the entity directly, which answer its view. */
  readonly monitored?: boolean;
  readonly scope?: MonitorScope | null;
}

/** The background run the last action started: still going, completed, or stopped short. */
export type EntityRun =
  | { readonly state: "running" }
  | { readonly state: "completed"; readonly summary: string | null }
  | { readonly state: "stopped" };

/** Which route each secondary action is served at. Total by type. */
const SECONDARY_ACTION_ROUTES: Record<SecondaryAction, MonitorActionRoute> = {
  addAllMissing: ADD_ALL_MISSING_ROUTE,
  reflectOwned: REFLECT_OWNED_ROUTE,
  searchAllMonitored: SEARCH_ALL_MONITORED_ROUTE,
};

const SCOPE_LABEL: Record<MonitorScopeChoice, string> = {
  futureScenes: SCOPE_FUTURE_SCENES,
  allScenes: SCOPE_ALL_SCENES,
};

// The wider scope asks for confirmation instead.
const SCOPE_DETAIL: Record<MonitorScopeChoice, string | null> = {
  futureScenes: NEW_RELEASES_ONLY_EXCLUDES_OLDER_SCENES,
  allScenes: ALL_SCENES_DETAIL,
};

/**
 * The scopes, in the order they render.
 *
 * The order is the label table's own rather than derived from the state: a varying order puts the
 * cheap option under the cursor sometimes and the expensive one others.
 */
const SCOPE_ORDER: readonly MonitorScopeChoice[] = membersOf(SCOPE_LABEL);

/** The secondary actions, in the order they render. */
const SECONDARY_ACTIONS: readonly SecondaryAction[] = membersOf(SECONDARY_LABEL);

/**
 * How `kind` reads, and whether it leaves anything to offer.
 *
 * @param about the entity the refusal is about, and the source its answer named
 * @param after whether a read or an action was refused. Only an action can have changed nothing.
 */
function describeMonitorRefusal(
  kind: MonitorRefusalKind,
  about: Pick<EntityMonitoringView, "kind" | "source">,
  after: "read" | "action",
): MonitorRefusal {
  switch (kind) {
    case "callerMayNotReachThisEntity":
      return {
        ...REFUSALS[kind],
        sentence: after === "read" ? callerMayNotRead(about.kind) : callerMayNotReach(about.kind),
      };
    case "noIdentityInThisNamespace":
      return { ...REFUSALS[kind], sentence: noLinkFromTheInstanceSource(about.kind, about.source) };
    case "severalIdentitiesInThisNamespace":
      return {
        ...REFUSALS[kind],
        sentence: severalLinksFromTheInstanceSource(about.kind, about.source),
      };
    default:
      return REFUSALS[kind];
  }
}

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

/** The tone a notice is stated in. The same members as the shared status kinds. */
type NoticeKind = "success" | "error" | "muted" | "warning";

/** A sentence and the tone it is stated in. */
export interface Notice {
  readonly kind: NoticeKind;
  readonly sentence: string;
}

/**
 * What the last gesture leaves, or null where there is nothing to say.
 *
 * A failure reads ahead of a refusal: an action that never arrived cannot also have been refused.
 * A direct change states the scope it left, and a run is reported once neither applies, a completed
 * one with its own result line.
 *
 * @param monitoredScope the scope an action that started no run left the entity monitored at, or
 * null
 * @param about the entity the gesture was for, and the source its read named, which a refusal
 * about the entity's identity is stated against
 */
export function controlNotice({
  failed,
  refusal,
  monitoredScope,
  run,
  about,
}: {
  failed: boolean;
  refusal: MonitorRefusalKind | null;
  monitoredScope: MonitorScopeChoice | null;
  run: EntityRun | null;
  about: Pick<EntityMonitoringView, "kind" | "source">;
}): Notice | null {
  if (failed) return { kind: "error", sentence: ACTION_DID_NOT_REACH_WHISPARR };
  if (refusal !== null && refusal !== "none") {
    const sentence = describeMonitorRefusal(refusal, about, "action").sentence;
    return sentence === null ? null : { kind: "error", sentence };
  }
  if (monitoredScope !== null) {
    return { kind: "success", sentence: monitoredScopeResult(monitoredScope) };
  }

  switch (run?.state) {
    case undefined:
      return null;
    case "running":
      return { kind: "success", sentence: RUN_STARTED };
    case "completed":
      return { kind: "muted", sentence: run.summary ?? RUN_FINISHED };
    case "stopped":
      return { kind: "warning", sentence: RUN_DID_NOT_FINISH };
  }
}

/**
 * The menu for one entity.
 *
 * @param view what the entity's own mount read answered
 * @param inFlight whether a monitor action for this entity is still on its way, which disables every
 * item so two cannot be in flight for one entity
 * @param setupReason why no action can be sent while a setup check fails, or null once all pass. It
 * outranks the in-flight reason, which clears on its own.
 */
export function monitorMenu(
  view: EntityMonitoringView & { kind: SelectableKind },
  inFlight: boolean,
  setupReason: string | null,
): MonitorMenu {
  const refusal = describeMonitorRefusal(view.refusal, view, "read");

  // One sentence, and the server's kind chooses it.
  const reason = refusal.sentence;
  if (refusal.leavesNothingToOffer) {
    // Only an answer that did not arrive can change when asked again. Every other refusal here
    // answers the same way.
    const readAgain =
      view.refusal === "didNotReachWhisparr"
        ? { label: TRY_AGAIN, reason: inFlight ? WAITING_FOR_WHISPARR : null, detail: null }
        : null;
    return { reason, items: [], readAgain };
  }

  const blocked = setupReason ?? (inFlight ? WAITING_FOR_WHISPARR : null);
  const face = (label: string, detail: string | null) => ({ label, reason: blocked, detail });

  // The same two rows mean two different things. On an unmonitored entity they are the monitor
  // gesture, and no row is marked because nothing is monitored yet. On a monitored entity they
  // report what Whisparr holds, so an answer that named no scope must leave every row unmarked.
  const offersAScopePair = OFFERS_A_SCOPE_PAIR[view.kind];
  const scopes: MonitorMenuItem[] = offersAScopePair
    ? SCOPE_ORDER.map((scope) => ({
        ...face(SCOPE_LABEL[scope], SCOPE_DETAIL[scope]),
        item: "scope" as const,
        scope,
        selected: view.monitored && scope === view.scope,
      }))
    : [];

  const monitorItem: MonitorMenuItem[] =
    scopes.length === 0 && !view.monitored
      ? [
          {
            ...face(VERB_LABEL.monitor, null),
            item: "monitor" as const,
          },
        ]
      : [];

  // Offered whatever the state, so the rows below it do not move under the pointer once the entity
  // is monitored.
  const unmonitor: MonitorMenuItem = {
    ...face(VERB_LABEL.unmonitor, UNMONITOR_KEEPS_MONITORED_SCENES),
    reason: blocked ?? (view.monitored ? null : notMonitoredReason(view.kind)),
    item: "unmonitor",
  };

  const secondary: MonitorMenuItem[] =
    view.present === true
      ? SECONDARY_ACTIONS.map((action) => ({
          ...face(SECONDARY_LABEL[action], SECONDARY_DETAIL[action]),
          item: "secondary" as const,
          action,
        }))
      : [];

  return { reason, items: [...scopes, ...monitorItem, unmonitor, ...secondary], readAgain: null };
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
      return MONITOR_ROUTE;
    case "unmonitor":
      return UNMONITOR_ROUTE;
    case "scope":
      return monitored ? SCOPE_ROUTE : MONITOR_ROUTE;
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
  `scope:${MonitorScopeChoice}` | "monitor" | "unmonitor" | `secondary:${SecondaryAction}`;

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

/** A verb the bulk route carries. The wire type admits null, which names no verb. */
type BulkVerb = NonNullable<MonitorBulkVerb>;

/** One action the selection overlay offers, already decided. */
export interface BulkMonitorAction {
  readonly key: MonitorMenuItemKey;
  readonly label: string;
  readonly verb: BulkVerb;
  /** The scope the request carries, or null where the verb expresses none. */
  readonly scope: MonitorScopeChoice | null;
  /** The same detail the entity menu states for this row. */
  readonly detail: string | null;
  /** Which menu row this is, which decides its confirmation. */
  readonly row: MenuRow;
}

/**
 * Which bulk verb each secondary action is carried out as, or null where the bulk route carries
 * none. Total by type.
 */
const SECONDARY_BULK_VERB: Record<SecondaryAction, BulkVerb | null> = {
  addAllMissing: null,
  reflectOwned: null,
  searchAllMonitored: "searchAllMonitored",
};

/**
 * What the selection bar offers for a selection of `kind` once every setup check passes.
 *
 * A selection can hold entities in every state, so no one entity's monitored state or refusal is
 * read. The scope rows are the monitor verb carrying that scope, and a studio already monitored is
 * moved to it.
 *
 * @param kind the entity kind of the selection
 */
export function bulkMonitorActions(kind: SelectableKind): readonly BulkMonitorAction[] {
  // The key comes from the row, through the same rules the menu uses.
  const action = (
    row: MenuRow,
    label: string,
    detail: string | null,
    verb: BulkVerb,
    scope: MonitorScopeChoice | null,
  ): BulkMonitorAction => ({ key: monitorMenuItemKey(row), label, verb, scope, detail, row });

  const monitor = OFFERS_A_SCOPE_PAIR[kind]
    ? SCOPE_ORDER.map((scope) =>
        action({ item: "scope", scope }, SCOPE_LABEL[scope], SCOPE_DETAIL[scope], "monitor", scope),
      )
    : [action({ item: "monitor" }, VERB_LABEL.monitor, null, "monitor", null)];

  const unmonitor = action(
    { item: "unmonitor" },
    VERB_LABEL.unmonitor,
    UNMONITOR_KEEPS_MONITORED_SCENES,
    "unmonitor",
    null,
  );

  const secondary = SECONDARY_ACTIONS.flatMap((secondaryAction) => {
    const verb = SECONDARY_BULK_VERB[secondaryAction];
    return verb === null
      ? []
      : [
          action(
            { item: "secondary", action: secondaryAction },
            SECONDARY_LABEL[secondaryAction],
            SECONDARY_DETAIL[secondaryAction],
            verb,
            null,
          ),
        ];
  });

  return [...monitor, unmonitor, ...secondary];
}
