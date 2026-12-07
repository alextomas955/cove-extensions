/**
 * Pure rules for the entity monitor menu: which items exist at all, which of them can be pressed,
 * and what each one is called.
 *
 * Every row is labelled from the menu set rather than from the scene tab's, because the menu above
 * the rows is already headed with the product's name.
 */
import type {
  AddAllMissingEnqueued,
  EntityMonitoringView,
  MonitorBulkVerb,
  MonitorRefusalKind,
  MonitorScope,
  ReflectOwnedEnqueued,
  ReflectOwnedSkipReason,
  WhisparrEntityKind,
} from "../wire";
import {
  ACTION_ADD_ALL_MISSING,
  ACTION_DID_NOT_REACH_WHISPARR,
  ACTION_REFLECT_OWNED,
  ACTION_SEARCH_ALL_MONITORED,
  INSTANCE_ANSWER_WAS_TOO_LARGE_TO_READ,
  INSTANCE_DID_NOT_REPORT_THE_CHANGE,
  INSTANCE_HOLDS_NO_SUCH_ENTRY,
  INSTANCE_OFFERS_NO_QUALITY_PROFILE,
  INSTANCE_OFFERS_NO_ROOT_FOLDER,
  INSTANCE_REFUSED,
  MENU_MONITOR,
  MENU_UNMONITOR,
  MONITORING_COULD_NOT_BE_READ,
  NO_AGREED_ROOT_FOR_THIS_ENTITY,
  callerMayNotReach,
  noLinkFromTheInstanceSource,
  NO_INSTANCE_CONNECTED,
  REFLECT_OWNED_SKIPPED,
  REFLECT_OWNED_SKIPPED_RENAME_SETTING_UNREADABLE,
  REFLECT_OWNED_SKIPPED_RENAMING_ON,
  REFLECT_OWNED_SKIPPED_SETTING_UNREADABLE,
  NEW_RELEASES_ONLY_EXCLUDES_OLDER_SCENES,
  SCOPE_ALL_SCENES,
  SCOPE_FUTURE_SCENES,
  severalLinksFromTheInstanceSource,
  WAITING_FOR_WHISPARR,
} from "../common/ui/copy";
import { membersOf } from "../common/lib/totalTableLogic";
import type { AsyncRegionState } from "../common/ui/asyncRegionLogic";

/** A scope a caller can actually choose. The wire type admits null, which is "take the default". */
export type MonitorScopeChoice = NonNullable<MonitorScope>;

/** A reason the server can name. The wire type admits null, which is "nothing was skipped". */
export type ReflectOwnedSkip = NonNullable<ReflectOwnedSkipReason>;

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
interface MenuItemFace {
  readonly label: string;
  /** The one sentence saying why it cannot be pressed, or null when it can. */
  readonly reason: string | null;
}

/** One item the menu offers. */
export type MonitorMenuItem =
  | (MenuItemFace & {
      readonly item: "scope";
      readonly scope: MonitorScopeChoice;
      readonly selected: boolean;
      /** What the scope does that its name does not say, or null. */
      readonly detail: string | null;
    })
  | (MenuItemFace & { readonly item: "monitor" })
  | (MenuItemFace & { readonly item: "unmonitor" })
  | (MenuItemFace & { readonly item: "secondary"; readonly action: SecondaryAction });

/** What the control offers for one entity. */
export interface MonitorMenu {
  /** Whether the control can be opened at all. */
  readonly available: boolean;
  /** The one sentence to state at the control, or null when there is nothing to say. */
  readonly reason: string | null;
  readonly items: readonly MonitorMenuItem[];
}

/** How one refusal kind reads, and whether it leaves anything to offer. */
export interface MonitorRefusal {
  /** The specified sentence, or null where nothing was refused. */
  readonly sentence: string | null;
  /**
   * Whether the entity cannot be monitored here at all. A refusal that was one attempt failing
   * leaves the control open, because emptying the menu would take away the retry.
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
  // describeMonitorRefusal.
  callerMayNotReachThisEntity: {
    sentence: callerMayNotReach("entity"),
    leavesNothingToOffer: true,
  },
  noIdentityInThisNamespace: {
    sentence: noLinkFromTheInstanceSource("entity", null),
    leavesNothingToOffer: true,
  },
  severalIdentitiesInThisNamespace: {
    sentence: severalLinksFromTheInstanceSource("entity", null),
    leavesNothingToOffer: true,
  },
  noQualityProfile: { sentence: INSTANCE_OFFERS_NO_QUALITY_PROFILE, leavesNothingToOffer: false },
  noRootFolder: { sentence: INSTANCE_OFFERS_NO_ROOT_FOLDER, leavesNothingToOffer: false },
  noAgreedRootForThisEntity: {
    sentence: NO_AGREED_ROOT_FOR_THIS_ENTITY,
    leavesNothingToOffer: false,
  },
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
 * Which kinds Whisparr can monitor.
 *
 * Total by type, so an entity kind added to the wire enum fails this build. Whisparr holds no entry
 * for a tag, so no tag page mounts this menu and the server refuses every monitor route for one.
 */
const MONITORABLE: Record<WhisparrEntityKind, boolean> = {
  studio: true,
  performer: true,
  tag: false,
};

/**
 * Which kinds express a narrower scope, and so are offered the pair rather than one plain toggle.
 *
 * Total by type. A performer expresses no date gate, so monitoring one is All-Scenes behaviour and
 * a pair would offer a choice that does not exist.
 */
const OFFERS_A_SCOPE_PAIR: Record<WhisparrEntityKind, boolean> = {
  studio: true,
  performer: false,
  tag: false,
};

/** What each secondary action is called. */
const SECONDARY_LABEL: Record<SecondaryAction, string> = {
  addAllMissing: ACTION_ADD_ALL_MISSING,
  reflectOwned: ACTION_REFLECT_OWNED,
  searchAllMonitored: ACTION_SEARCH_ALL_MONITORED,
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

/**
 * Which answer each acting route serves, named as the component the emitted wire document declares
 * for that route's 200 response.
 *
 * Four of the six answer the entity's own state and two answer an enqueued job, so one stand-in
 * type for all six would typecheck only while every answer spells one member the same way.
 * `monitorRoutes.test.ts` reads these values against the document itself.
 */
export const MONITOR_ACTION_ANSWER_SCHEMAS = {
  [MONITOR_ROUTE]: "EntityMonitoringView",
  [UNMONITOR_ROUTE]: "EntityMonitoringView",
  [SCOPE_ROUTE]: "EntityMonitoringView",
  [SEARCH_ALL_MONITORED_ROUTE]: "EntityMonitoringView",
  [REFLECT_OWNED_ROUTE]: "ReflectOwnedEnqueued",
  [ADD_ALL_MISSING_ROUTE]: "AddAllMissingEnqueued",
} as const;

/** One route an action is carried out at. */
export type MonitorActionRoute = keyof typeof MONITOR_ACTION_ANSWER_SCHEMAS;

/** Whatever one of those routes can answer. */
export type MonitorActionAnswer =
  EntityMonitoringView | ReflectOwnedEnqueued | AddAllMissingEnqueued;

/** Which route each secondary action is served at. Total by type. */
const SECONDARY_ACTION_ROUTES: Record<SecondaryAction, MonitorActionRoute> = {
  addAllMissing: ADD_ALL_MISSING_ROUTE,
  reflectOwned: REFLECT_OWNED_ROUTE,
  searchAllMonitored: SEARCH_ALL_MONITORED_ROUTE,
};

// Total by type, so a reason added to the wire enum fails this build rather than rendering a
// sentence about a setting nobody read.
const REFLECT_OWNED_SKIP_SENTENCE: Record<ReflectOwnedSkip, string> = {
  hardLinksOff: REFLECT_OWNED_SKIPPED,
  hardLinkSettingUnreadable: REFLECT_OWNED_SKIPPED_SETTING_UNREADABLE,
  renamingOn: REFLECT_OWNED_SKIPPED_RENAMING_ON,
  renameSettingUnreadable: REFLECT_OWNED_SKIPPED_RENAME_SETTING_UNREADABLE,
};

const SCOPE_LABEL: Record<MonitorScopeChoice, string> = {
  futureScenes: SCOPE_FUTURE_SCENES,
  allScenes: SCOPE_ALL_SCENES,
};

// The wider scope asks for confirmation instead.
const SCOPE_DETAIL: Record<MonitorScopeChoice, string | null> = {
  futureScenes: NEW_RELEASES_ONLY_EXCLUDES_OLDER_SCENES,
  allScenes: null,
};

/** The refusal kinds, so a caller covering all of them cannot miss one. */
export const MONITOR_REFUSAL_KINDS: readonly MonitorRefusalKind[] = membersOf(REFUSALS);

/**
 * The scopes, in the order they render.
 *
 * The order is the label table's own rather than derived from the state: a varying order puts the
 * cheap option under the cursor sometimes and the expensive one others.
 */
export const SCOPE_ORDER: readonly MonitorScopeChoice[] = membersOf(SCOPE_LABEL);

/** The scope taken when the reader takes none. */
const DEFAULT_SCOPE: MonitorScopeChoice = "futureScenes";

/** The secondary actions, in the order they render. */
export const SECONDARY_ACTIONS: readonly SecondaryAction[] = membersOf(SECONDARY_LABEL);

/**
 * How `kind` reads, and whether it leaves anything to offer.
 *
 * @param about the entity the refusal is about, and the source its answer named
 */
export function describeMonitorRefusal(
  kind: MonitorRefusalKind,
  about: Pick<EntityMonitoringView, "kind" | "source">,
): MonitorRefusal {
  switch (kind) {
    case "callerMayNotReachThisEntity":
      return { ...REFUSALS[kind], sentence: callerMayNotReach(about.kind) };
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
 * Whether pressing `item` marks every scene the instance already lists as wanted.
 *
 * True of the wider scope row, and of the standalone monitor row, which is what a kind expressing no
 * scope pair is offered and covers the back catalogue with no scope to name.
 */
export function marksTheBackCatalogue(item: MonitorMenuItem): boolean {
  return item.item === "monitor" || (item.item === "scope" && item.scope === "allScenes");
}

/** What `reason` states at the control when reflect owned linked nothing. */
export function describeReflectOwnedSkip(reason: ReflectOwnedSkip): string {
  return REFLECT_OWNED_SKIP_SENTENCE[reason];
}

function memberOf(answer: unknown, member: string): unknown {
  return answer !== null && typeof answer === "object"
    ? (answer as Record<string, unknown>)[member]
    : null;
}

/**
 * The refusal `answer` carries, or null where it carries none this build recognises.
 *
 * An answer with no such member is a live path, not a guarded-against one: the POST helper resolves
 * an empty object for an empty 2xx body and for an unparseable one. Validated against the key set
 * of the sentence record, so a kind added to the wire enum is accepted here and still forces a
 * sentence decision there.
 */
export function monitorRefusalIn(answer: unknown): MonitorRefusalKind | null {
  const value = memberOf(answer, "refusal");
  return typeof value === "string" && Object.hasOwn(REFUSALS, value)
    ? (value as MonitorRefusalKind)
    : null;
}

/** The skip reason `answer` carries, or null where it carries none this build recognises. */
export function reflectOwnedSkipIn(answer: unknown): ReflectOwnedSkip | null {
  const value = memberOf(answer, "skipped");
  return typeof value === "string" && Object.hasOwn(REFLECT_OWNED_SKIP_SENTENCE, value)
    ? (value as ReflectOwnedSkip)
    : null;
}

/**
 * What `kind` states beneath the control, or null where it states nothing there.
 *
 * The same flag decides both surfaces. A refusal that leaves nothing to offer speaks in the
 * control's own name and is silent here, so the two cannot disagree about where a reason is given.
 */
export function refusalNoticeFor(kind: MonitorRefusalKind): string | null {
  const refusal = REFUSALS[kind];
  return refusal.leavesNothingToOffer ? null : refusal.sentence;
}

/**
 * The one sentence beneath the control after the last gesture, or null where there is none.
 *
 * The precedence is over the sentences rather than over the inputs, which is what keeps a healthy
 * answer from silencing a skip: `none` is a refusal kind and is what every healthy read answers, so
 * a branch stopping at a non-null refusal would answer null for the common case and never reach the
 * skip. Falling through on a null sentence also covers the kinds that empty the menu.
 *
 * A failure reads ahead of both: an action that never arrived cannot also have been refused.
 */
export function controlNotice({
  failed,
  refusal,
  skip,
}: {
  failed: boolean;
  refusal: MonitorRefusalKind | null;
  skip: ReflectOwnedSkip | null;
}): string | null {
  if (failed) return ACTION_DID_NOT_REACH_WHISPARR;
  const refused = refusal === null ? null : refusalNoticeFor(refusal);
  if (refused !== null) return refused;
  return skip === null ? null : describeReflectOwnedSkip(skip);
}

/**
 * Why the control cannot be pressed, or null where it can.
 *
 * A failed read says so rather than falling back to the unmonitored look, and a read still in
 * flight names no reason: the control is dimmed while it runs and there is nothing yet to state.
 *
 * @param region which of the four states the entity's own read is in
 * @param menu the entity's menu, or null before its read answered
 */
export function controlUnavailability(
  region: AsyncRegionState,
  menu: MonitorMenu | null,
): string | null {
  if (region.status === "failed") return MONITORING_COULD_NOT_BE_READ;
  if (region.status === "reading") return null;
  if (menu === null || menu.available) return null;
  return menu.reason ?? MONITORING_COULD_NOT_BE_READ;
}

/**
 * The menu for one entity.
 *
 * @param view what the entity's own mount read answered
 * @param inFlight whether a monitor action for this entity is still on its way, which disables every
 * item so two cannot be in flight for one entity
 */
export function monitorMenu(view: EntityMonitoringView, inFlight: boolean): MonitorMenu {
  const refusal = describeMonitorRefusal(view.refusal, view);

  // One sentence, and the server's kind chooses it.
  const reason = refusal.sentence;
  const available = !refusal.leavesNothingToOffer && MONITORABLE[view.kind];
  if (!available) {
    return { available, reason, items: [] };
  }

  const face = (label: string) => ({ label, reason: inFlight ? WAITING_FOR_WHISPARR : null });

  // The same two rows mean two different things. On an unmonitored entity they are the monitor
  // gesture and the mark is the choice this menu will carry out. On a monitored entity they report
  // what Whisparr holds, so an answer that named no scope must leave every row unmarked.
  const offersAScopePair = OFFERS_A_SCOPE_PAIR[view.kind];
  const scopes: MonitorMenuItem[] = offersAScopePair
    ? SCOPE_ORDER.map((scope) => ({
        ...face(SCOPE_LABEL[scope]),
        item: "scope" as const,
        scope,
        selected: view.monitored ? scope === view.scope : scope === DEFAULT_SCOPE,
        detail: SCOPE_DETAIL[scope],
      }))
    : [];

  const monitorItem: MonitorMenuItem[] =
    scopes.length === 0 && !view.monitored
      ? [
          {
            ...face(MENU_MONITOR),
            item: "monitor" as const,
          },
        ]
      : [];

  if (!view.monitored) {
    return { available, reason, items: [...scopes, ...monitorItem] };
  }

  const unmonitor: MonitorMenuItem = {
    ...face(MENU_UNMONITOR),
    item: "unmonitor",
  };

  const secondary: MonitorMenuItem[] = SECONDARY_ACTIONS.map((action) => ({
    ...face(SECONDARY_LABEL[action]),
    item: "secondary" as const,
    action,
  }));

  return { available, reason, items: [...scopes, unmonitor, ...secondary] };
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

export function monitorMenuItemKey(item: MonitorMenuItem): MonitorMenuItemKey {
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
  /** Whether pressing it marks every scene the instance already lists as wanted. */
  readonly marksTheBackCatalogue: boolean;
}

/** What a selection of one entity kind can be offered against one connection. */
export interface BulkMonitorOffer {
  readonly actions: readonly BulkMonitorAction[];
  /** The one sentence to state when nothing can be offered, or null when something can. */
  readonly reason: string | null;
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
 * What the selection bar offers for a selection of `kind`.
 *
 * Only what is true of the connection decides the offer. A selection can hold entities in every
 * state, so no one entity's monitored state or refusal is read. The scope rows are the monitor
 * verb: the bulk route carries no scope change.
 *
 * @param kind the entity kind of the selection
 * @param configured whether an instance is connected
 */
export function bulkMonitorActions(
  kind: WhisparrEntityKind,
  configured: boolean,
): BulkMonitorOffer {
  if (!configured) {
    return { actions: [], reason: NO_INSTANCE_CONNECTED };
  }
  if (!MONITORABLE[kind]) {
    return { actions: [], reason: null };
  }

  const monitor: BulkMonitorAction[] = OFFERS_A_SCOPE_PAIR[kind]
    ? SCOPE_ORDER.map((scope) => ({
        key: `scope:${scope}` as const,
        label: SCOPE_LABEL[scope],
        verb: "monitor" as const,
        scope,
        marksTheBackCatalogue: scope === "allScenes",
      }))
    : [
        {
          key: "monitor",
          label: MENU_MONITOR,
          verb: "monitor",
          scope: null,
          marksTheBackCatalogue: true,
        },
      ];

  const unmonitor: BulkMonitorAction = {
    key: "unmonitor",
    label: MENU_UNMONITOR,
    verb: "unmonitor",
    scope: null,
    marksTheBackCatalogue: false,
  };

  const secondary = SECONDARY_ACTIONS.flatMap((action): BulkMonitorAction[] => {
    const verb = SECONDARY_BULK_VERB[action];
    return verb === null
      ? []
      : [
          {
            key: `secondary:${action}`,
            label: SECONDARY_LABEL[action],
            verb,
            scope: null,
            marksTheBackCatalogue: false,
          },
        ];
  });

  return { actions: [...monitor, unmonitor, ...secondary], reason: null };
}
