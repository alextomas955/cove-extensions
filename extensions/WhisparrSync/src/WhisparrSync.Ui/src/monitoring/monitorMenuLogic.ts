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
  WhisparrEntityState,
} from "../wire";
import {
  ACTION_ADD_ALL_MISSING,
  ADD_MY_SCENES_DETAIL,
  ALL_SCENES_DETAIL,
  allScenesConfirmation,
  ACTION_REFLECT_OWNED,
  ACTION_SEARCH_ALL_MONITORED,
  CHANGE_DID_NOT_FINISH,
  CHANGE_NEEDS_CONFIGURE_PERMISSION,
  CHANGE_WAS_REFUSED,
  CHOSEN_QUALITY_PROFILE_GONE,
  CHOSEN_ROOT_FOLDER_GONE,
  COULD_NOT_REACH_WHISPARR,
  INSTANCE_ANSWER_WAS_TOO_LARGE_TO_READ,
  INSTANCE_DID_NOT_REPORT_THE_CHANGE,
  INSTANCE_HOLDS_NO_SUCH_ENTRY,
  INSTANCE_OFFERS_NO_QUALITY_PROFILE,
  INSTANCE_OFFERS_NO_ROOT_FOLDER,
  KEY_REFUSED_ELSEWHERE,
  LINK_MY_FILES_DETAIL,
  METADATA_SOURCE_NOT_READ,
  monitoredScopeResult,
  monitorSelectionTitle,
  namingTheChoice,
  UNMONITOR_KEEPS_MONITORED_SCENES,
  NO_AGREED_ROOT_FOR_THIS_ENTITY,
  NO_ROOT_FOLDER_IN_THIS_LIBRARY_PATH,
  callerMayNotRead,
  callerMayNotReach,
  newReleasesConfirmation,
  noLinkFromTheInstanceSource,
  NO_INSTANCE_CONNECTED,
  NEW_RELEASES_ONLY_EXCLUDES_OLDER_SCENES,
  SEARCH_ALL_MONITORED_DETAIL,
  SEARCHING_FOR_MONITORED_SCENES,
  RUN_IS_RUNNING,
  RUN_IS_WAITING,
  SCOPE_ALL_SCENES,
  SCOPE_FUTURE_SCENES,
  scopeNeedsMonitoring,
  searchAllMonitoredConfirmation,
  SETUP_IS_BEING_CHECKED,
  severalLinksFromTheInstanceSource,
  statusNotRead,
  STATUS_NEEDS_VIDEOS_VIEW,
  stoppedMonitoringResult,
  VERB_LABEL,
  WAITING_FOR_WHISPARR,
  WHISPARR_REFUSED_THE_READ,
} from "../common/ui/copy";
import type { RunReport } from "../common/lib/runReport";
import type { LineMark } from "../common/ui/MarkedLine";
import { membersOf } from "../common/lib/totalTableLogic";

/** A scope a caller can actually choose. The wire type admits null, which is "take the default". */
export type MonitorScopeChoice = NonNullable<MonitorScope>;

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
  | { readonly item: "scope"; readonly scope: MonitorScopeChoice }
  | { readonly item: "monitor" }
  | { readonly item: "unmonitor" }
  | { readonly item: "secondary"; readonly action: SecondaryAction };

/** One item the menu offers. */
export type MonitorMenuItem =
  | (MenuItemFace & {
      readonly item: "scope";
      readonly scope: MonitorScopeChoice;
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
 * What each refusal of an action reads as.
 *
 * Total by type, so a kind added to the wire enum fails this build. One sentence per kind and never
 * two combined: the server has already chosen which reason the reader gets.
 */
const REFUSALS: Record<MonitorRefusalKind, string | null> = {
  none: null,
  notConfigured: NO_INSTANCE_CONNECTED,
  // These three are stated against the entity and the source its answer named, by
  // describeMonitorRefusal, so the table holds no sentence for them.
  callerMayNotReachThisEntity: null,
  noIdentityInThisNamespace: null,
  severalIdentitiesInThisNamespace: null,
  noQualityProfile: INSTANCE_OFFERS_NO_QUALITY_PROFILE,
  noRootFolder: INSTANCE_OFFERS_NO_ROOT_FOLDER,
  noAgreedRootForThisEntity: NO_AGREED_ROOT_FOR_THIS_ENTITY,
  noRootFolderInThisLibraryPath: NO_ROOT_FOLDER_IN_THIS_LIBRARY_PATH,
  // describeMonitorRefusal states these two with the name the answer carries.
  chosenQualityProfileGone: null,
  chosenRootFolderGone: null,
  didNotReachWhisparr: COULD_NOT_REACH_WHISPARR,
  instanceRefused: CHANGE_WAS_REFUSED,
  answerTooLargeToRead: INSTANCE_ANSWER_WAS_TOO_LARGE_TO_READ,
  metadataSourceNotRead: METADATA_SOURCE_NOT_READ,
  instanceHoldsNoSuchEntity: INSTANCE_HOLDS_NO_SUCH_ENTRY,
  instanceDidNotReportTheChange: INSTANCE_DID_NOT_REPORT_THE_CHANGE,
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
 * names it.
 */
export interface MonitorActionAnswer {
  readonly refusal: MonitorRefusalKind;
  /** The stored choice a refusal names. Only a route that adds answers one. */
  readonly goneChoice?: string | null;
  readonly jobId?: string | null;
  /** These three are answered by the routes that change the entity directly, with its view. */
  readonly present?: boolean | null;
  readonly monitored?: boolean;
  readonly scope?: MonitorScope | null;
}

/** An action the server answered, and the route it was sent to. */
export interface AnsweredAction {
  readonly verb: MonitorActionRoute;
  readonly answer: MonitorActionAnswer;
}

/** The background run the last action started: queued, still going, or ended with its report. */
export type EntityRun =
  { readonly state: "pending" | "running" } | ({ readonly state: "ended" } & RunReport);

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

const SCOPE_DETAIL: Record<MonitorScopeChoice, string> = {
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
 * How a refusal reads, or null where nothing was refused.
 *
 * @param answer the refusal, and the stored choice it names where it names one
 * @param about the entity the refusal is about, and the source its answer named
 * @param after whether a read or an action was refused. Only an action can have changed nothing.
 */
function describeMonitorRefusal(
  { refusal: kind, goneChoice }: Pick<MonitorActionAnswer, "refusal" | "goneChoice">,
  about: Pick<EntityMonitoringView, "kind" | "source">,
  after: "read" | "action",
): string | null {
  switch (kind) {
    case "callerMayNotReachThisEntity":
      return after === "read" ? callerMayNotRead(about.kind) : callerMayNotReach(about.kind);
    case "noIdentityInThisNamespace":
      return noLinkFromTheInstanceSource(about.kind, about.source);
    case "severalIdentitiesInThisNamespace":
      return severalLinksFromTheInstanceSource(about.kind, about.source);
    case "instanceRefused":
      return after === "read" ? WHISPARR_REFUSED_THE_READ : REFUSALS[kind];
    case "chosenQualityProfileGone":
      return namingTheChoice(CHOSEN_QUALITY_PROFILE_GONE, goneChoice);
    case "chosenRootFolderGone":
      return namingTheChoice(CHOSEN_ROOT_FOLDER_GONE, goneChoice);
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

/** Whether `item` does something Cove cannot undo: it puts older scenes on the exclusion list. */
export function cannotBeUndone(item: MenuRow): boolean {
  return item.item === "scope" && item.scope === "futureScenes";
}

/**
 * Whether the entity's read shows the state that a press on `verb` asks for. A verb that only starts
 * a job or a search leaves no state to show.
 *
 * @param scope the scope the press sent, or null where it named none
 */
export function showsStateAskedFor(
  view: EntityMonitoringView | null,
  verb: MonitorActionRoute,
  scope: MonitorScope | null,
): boolean {
  if (view?.refusal !== "none") return false;
  switch (verb) {
    case "monitor":
    case "scope":
      return view.monitored && (scope === null || view.scope === scope);
    case "unmonitor":
      return !view.monitored;
    default:
      return false;
  }
}

/** Whether a change that Whisparr took is followed by a job that links files. */
export function startsALinkingJob(verb: MonitorActionRoute, scope: MonitorScope | null): boolean {
  return verb === "monitor" || (verb === "scope" && scope === "allScenes");
}

/** The last gesture's answer, and the mark it is stated with. */
export interface Outcome {
  readonly mark: LineMark;
  readonly sentence: string;
}

// A route that only starts a run answers its job, whose own state is the result.
function directResult({ verb, answer }: AnsweredAction, kind: WhisparrEntityKind): string | null {
  switch (verb) {
    case "monitor":
    case "scope": {
      if (answer.monitored !== true) return null;
      // A performer has no narrower scope, so its answer names none.
      const scope = answer.scope ?? (kind === "performer" ? "allScenes" : null);
      return scope === null ? null : monitoredScopeResult(scope);
    }
    case "unmonitor":
      return answer.monitored === false ? stoppedMonitoringResult(kind) : null;
    case "search-all-monitored":
      return SEARCHING_FOR_MONITORED_SCENES;
    default:
      return null;
  }
}

/**
 * What the last gesture leaves, or null where there is nothing to say.
 *
 * A failure reads ahead of a refusal: an action that never arrived cannot also have been refused.
 * A direct change states what it left, unless the run it started ended with a problem. Any other run
 * is reported from its start, and an ended one with its own line.
 *
 * @param answered the action the server answered, or null where it answered none
 * @param about the entity the gesture was for, and the source its read named, which a refusal
 * about the entity's identity is stated against
 */
export function controlNotice({
  failed,
  answered,
  run,
  about,
}: {
  failed: boolean;
  answered: AnsweredAction | null;
  run: EntityRun | null;
  about: Pick<EntityMonitoringView, "kind" | "source">;
}): Outcome | null {
  if (failed) return { mark: "problem", sentence: CHANGE_DID_NOT_FINISH };
  if (answered === null) return null;

  const refused = describeMonitorRefusal(answered.answer, about, "action");
  if (refused !== null) return { mark: "problem", sentence: refused };

  // The scope route leaves the flag alone, so a studio that is not monitored stays so. The read
  // that follows makes the same row the one that starts monitoring.
  if (answered.verb === "scope" && answered.answer.monitored === false) {
    return { mark: "problem", sentence: scopeNeedsMonitoring(about.kind) };
  }

  // Whisparr changed nothing, because the entity was removed there after the page was read.
  if (answered.verb === "unmonitor" && answered.answer.present === false) {
    return { mark: "info", sentence: INSTANCE_HOLDS_NO_SUCH_ENTRY };
  }

  const result = directResult(answered, about.kind);
  const endedInAProblem = run?.state === "ended" && run.tone === "problem";
  if (result !== null && !endedInAProblem) return { mark: "done", sentence: result };

  switch (run?.state) {
    case undefined:
      return null;
    case "pending":
      return { mark: "busy", sentence: RUN_IS_WAITING };
    case "running":
      return { mark: "busy", sentence: RUN_IS_RUNNING };
    case "ended":
      return { mark: run.tone, sentence: run.line };
  }
}

function refusedMenu(
  refusal: EntityMonitoringView["refusal"],
  sentence: string,
  setupReason: string | null,
): MonitorMenu {
  // Whisparr answers a wrong API key as a refusal, and only the setup says that the key is why.
  const keyRefused = refusal === "instanceRefused" && setupReason === KEY_REFUSED_ELSEWHERE;
  return {
    reason: {
      kind: refusal === "callerMayNotReachThisEntity" ? "permission" : "problem",
      sentence: keyRefused ? setupReason : sentence,
    },
    items: [],
    // Every other refusal answers the same way when asked again.
    offersReadAgain:
      refusal === "didNotReachWhisparr" || (refusal === "instanceRefused" && !keyRefused),
  };
}

/**
 * The menu for one entity.
 *
 * @param view what the entity's own mount read answered
 * @param inFlight whether a monitor action for this entity is still on its way, which disables every
 * item so two cannot be in flight for one entity
 * @param setupReason why no action can be sent while a setup check fails, or null once all pass. It
 * outranks the in-flight reason, which clears on its own.
 * @param canChange false for an account that cannot change Whisparr, which is offered no item
 */
export function monitorMenu(
  view: EntityMonitoringView & { kind: SelectableKind },
  inFlight: boolean,
  setupReason: string | null,
  canChange: boolean,
): MonitorMenu {
  // The server's kind chooses the sentence. What Whisparr has for the entity is then unknown, so no
  // item can be offered against it.
  const refused = describeMonitorRefusal(view, view, "read");
  if (refused !== null) return refusedMenu(view.refusal, refused, setupReason);

  if (!canChange) {
    return {
      reason: { kind: "permission", sentence: CHANGE_NEEDS_CONFIGURE_PERMISSION },
      items: [],
      offersReadAgain: false,
    };
  }

  const blocked = setupReason ?? (inFlight ? WAITING_FOR_WHISPARR : null);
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
      setupReason === null
        ? null
        : {
            kind: setupReason === SETUP_IS_BEING_CHECKED ? "busy" : "problem",
            sentence: setupReason,
          },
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

/** `row` and the selection it covers, heading its confirmation and its result. */
export function selectionTitle(row: MenuRow, count: number, kind: SelectableKind): string {
  switch (row.item) {
    case "scope":
      return monitorSelectionTitle(
        row.scope === "futureScenes" ? "newReleases" : "allScenes",
        count,
        kind,
      );
    case "secondary":
      return monitorSelectionTitle("searchAllMonitored", count, kind);
    default:
      return monitorSelectionTitle(row.item, count, kind);
  }
}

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
    : [action({ item: "monitor" }, VERB_LABEL.monitor, ALL_SCENES_DETAIL, "monitor", null)];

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
