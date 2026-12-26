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
  ALL_SCENES_DETAIL,
  allScenesConfirmation,
  CHANGE_DID_NOT_FINISH,
  CHANGE_NEEDS_CONFIGURE_PERMISSION,
  CHOSEN_QUALITY_PROFILE_GONE,
  COULD_NOT_REACH_WHISPARR,
  fillRefusal,
  INSTANCE_ANSWER_WAS_TOO_LARGE_TO_READ,
  INSTANCE_OFFERS_NO_QUALITY_PROFILE,
  INSTANCE_OFFERS_NO_ROOT_FOLDER,
  NO_AGREED_ROOT_FOR_THIS_ENTITY,
  NO_ROOT_FOLDER_FOR_THE_PATH,
  callerMayNotRead,
  callerMayNotReach,
  newReleasesConfirmation,
  noLinkFromTheInstanceSource,
  NO_INSTANCE_CONNECTED,
  NEW_RELEASES_ONLY_EXCLUDES_OLDER_SCENES,
  type RefusalNames,
  RUN_IS_RUNNING,
  RUN_IS_WAITING,
  SCOPE_ALL_SCENES,
  SCOPE_FUTURE_SCENES,
  severalLinksFromTheInstanceSource,
  statusNotRead,
  STATUS_NEEDS_VIDEOS_VIEW,
  VERB_LABEL,
  WAITING_FOR_WHISPARR,
  WHISPARR_REFUSED_THE_READ,
} from "../common/ui/copy";
import {
  ACTION_ADD_ALL_MISSING,
  ADD_MY_SCENES_DETAIL,
  ACTION_REFLECT_OWNED,
  ACTION_SEARCH_ALL_MONITORED,
  CHANGE_WAS_REFUSED,
  INSTANCE_DID_NOT_REPORT_THE_CHANGE,
  INSTANCE_HOLDS_NO_SUCH_ENTRY,
  LINK_MY_FILES_DETAIL,
  METADATA_SOURCE_NOT_READ,
  monitoredScopeResult,
  monitorSelectionTitle,
  UNMONITOR_KEEPS_MONITORED_SCENES,
  SEARCH_ALL_MONITORED_DETAIL,
  SEARCHING_FOR_MONITORED_SCENES,
  scopeNeedsMonitoring,
  searchAllMonitoredConfirmation,
  stoppedMonitoringResult,
} from "./monitoringCopy";
import type { Press } from "../common/lib/pressLogic";
import type { FollowedRun } from "../common/lib/runReport";
import type { SetupState } from "../common/lib/setupLogic";
import type { LineMark } from "../common/ui/MarkedLine";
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
  // describeMonitorRefusal states these two with the name the answer carries.
  noRootFolderInThisLibraryPath: null,
  chosenQualityProfileGone: null,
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

/** One route an action is carried out at, off the entity's own base. */
export type MonitorActionRoute =
  "monitor" | "unmonitor" | "scope" | "search-all-monitored" | "reflect-owned" | "add-all-missing";

/**
 * What the control reads off any of those routes' answers. A route that starts a background run
 * names it. Only a route that adds answers a refusal that names something.
 */
export interface MonitorActionAnswer extends RefusalNames {
  readonly refusal: MonitorRefusalKind;
  readonly jobId?: string | null;
  /** These three are answered by the routes that change the entity directly, with its view. */
  readonly present?: boolean | null;
  readonly monitored?: boolean;
  readonly scope?: MonitorScope | null;
}

/** What one press sends, and whether the entity's read already showed the state it asks for. */
export interface MonitorAction {
  readonly verb: MonitorActionRoute;
  /** Null where the verb names none. Only monitor and scope read one. */
  readonly scope: MonitorScope | null;
  /** Seeing the state after the press then says nothing about the press. */
  readonly alreadyShown: boolean;
}

export type MonitorPress = Press<MonitorAction, MonitorActionAnswer>;

/** Which route each secondary action is served at. Total by type. */
const SECONDARY_ACTION_ROUTES: Record<SecondaryAction, MonitorActionRoute> = {
  addAllMissing: "add-all-missing",
  reflectOwned: "reflect-owned",
  searchAllMonitored: "search-all-monitored",
};

const SCOPE_LABEL: Record<MonitorScope, string> = {
  futureScenes: SCOPE_FUTURE_SCENES,
  allScenes: SCOPE_ALL_SCENES,
};

const SCOPE_DETAIL: Record<MonitorScope, string> = {
  futureScenes: NEW_RELEASES_ONLY_EXCLUDES_OLDER_SCENES,
  allScenes: ALL_SCENES_DETAIL,
};

/**
 * The scopes, in the order they render.
 *
 * The order is the label table's own rather than derived from the state: a varying order puts the
 * cheap option under the cursor sometimes and the expensive one others.
 */
const SCOPE_ORDER: readonly MonitorScope[] = membersOf(SCOPE_LABEL);

/** The secondary actions, in the order they render. */
const SECONDARY_ACTIONS: readonly SecondaryAction[] = membersOf(SECONDARY_LABEL);

/**
 * How a refusal reads, or null where nothing was refused.
 *
 * @param answer the refusal, and what it names where it names something
 * @param about the entity the refusal is about, and the source its answer named
 * @param after whether a read or an action was refused. Only an action can have changed nothing.
 */
function describeMonitorRefusal(
  { refusal: kind, ...names }: Pick<MonitorActionAnswer, "refusal" | keyof RefusalNames>,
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
    case "noRootFolderInThisLibraryPath":
      return fillRefusal(NO_ROOT_FOLDER_FOR_THE_PATH, names);
    case "instanceRefused":
      return after === "read" ? WHISPARR_REFUSED_THE_READ : REFUSALS[kind];
    case "chosenQualityProfileGone":
      return fillRefusal(CHOSEN_QUALITY_PROFILE_GONE, names);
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

/**
 * Whether the read shows that a press whose answer was lost made its change in full. A job that links
 * files follows some changes, and no read shows whether that job was started.
 */
function tookFullEffect(
  { verb, scope, alreadyShown }: MonitorAction,
  view: EntityMonitoringView | null,
): boolean {
  const startsALinkingJob = verb === "monitor" || (verb === "scope" && scope === "allScenes");
  return !alreadyShown && !startsALinkingJob && showsStateAskedFor(view, verb, scope);
}

/** The last gesture's answer, and the mark it is stated with. */
export interface Outcome {
  readonly mark: LineMark;
  readonly sentence: string;
}

// A route that only starts a run answers its job, whose own state is the result.
function directResult(
  verb: MonitorActionRoute,
  answer: MonitorActionAnswer,
  kind: SelectableKind,
): string | null {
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
 * What a press on the control came to, or null where there is nothing to say.
 *
 * @param about the entity the press was for, with its last read or null before one
 * @param menuReason what the menu states, which is why Cove did not take a press: a refused press
 * reads the setup and the account again
 * @param run the background run the press started, or null where it started none
 */
export function controlNotice(
  press: MonitorPress,
  {
    kind,
    view,
    menuReason,
    run,
  }: {
    readonly kind: SelectableKind;
    readonly view: EntityMonitoringView | null;
    readonly menuReason: MenuReason | null;
    readonly run: FollowedRun | null;
  },
): Outcome | null {
  switch (press.kind) {
    case "atRest":
      return null;
    case "inFlight":
      return { mark: "busy", sentence: WAITING_FOR_WHISPARR };
    case "refused":
      if (menuReason === null) return null;
      return {
        mark: menuReason.kind === "busy" ? "busy" : "problem",
        sentence: menuReason.sentence,
      };
    case "unanswered":
      if (tookFullEffect(press.sent, view)) return null;
      return { mark: "problem", sentence: CHANGE_DID_NOT_FINISH };
    case "answered": {
      const { sent, answer } = press;
      if (answer.refusal === "didNotReachWhisparr" && tookFullEffect(sent, view)) return null;
      return answeredNotice(sent.verb, answer, { kind, source: view?.source ?? null }, run);
    }
  }
}

/**
 * What an answered press states. A direct change states what it left, unless the run it started
 * ended with a problem. Any other run is reported from its start, and an ended one with its own line.
 */
function answeredNotice(
  verb: MonitorActionRoute,
  answer: MonitorActionAnswer,
  about: { readonly kind: SelectableKind; readonly source: EntityMonitoringView["source"] },
  run: FollowedRun | null,
): Outcome | null {
  const refused = describeMonitorRefusal(answer, about, "action");
  if (refused !== null) return { mark: "problem", sentence: refused };

  // The scope route leaves the flag alone, so a studio that is not monitored stays so. The read
  // that follows makes the same row the one that starts monitoring.
  if (verb === "scope" && answer.monitored === false) {
    return { mark: "problem", sentence: scopeNeedsMonitoring(about.kind) };
  }

  // Whisparr changed nothing, because the entity was removed there after the page was read.
  if (verb === "unmonitor" && answer.present === false) {
    return { mark: "info", sentence: INSTANCE_HOLDS_NO_SUCH_ENTRY };
  }

  const result = directResult(verb, answer, about.kind);
  const endedInAProblem = run?.state === "ended" && run.tone !== "info";
  if (result !== null && !endedInAProblem) return { mark: "done", sentence: result };

  switch (run?.state) {
    case undefined:
      return null;
    case "pending":
      return { mark: "busy", sentence: RUN_IS_WAITING };
    case "running":
      return { mark: "busy", sentence: RUN_IS_RUNNING };
    case "ended":
      return { mark: run.tone === "info" ? "info" : "problem", sentence: run.line };
  }
}

function refusedMenu(
  refusal: EntityMonitoringView["refusal"],
  sentence: string,
  setup: SetupState,
): MonitorMenu {
  // Whisparr answers a wrong API key as a refusal, and only the setup says that the key is why.
  const keyRefused =
    refusal === "instanceRefused" && setup.kind === "failed" && setup.reason === "keyRejected";
  return {
    reason: {
      kind: refusal === "callerMayNotReachThisEntity" ? "permission" : "problem",
      sentence: keyRefused ? setup.sentence : sentence,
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

/** One action the selection overlay offers, already decided. */
export interface BulkMonitorAction {
  readonly key: MonitorMenuItemKey;
  readonly label: string;
  readonly verb: MonitorBulkVerb;
  /** The scope the request carries, or null where the verb expresses none. */
  readonly scope: MonitorScope | null;
  /** The same detail the entity menu states for this row. */
  readonly detail: string | null;
  /** Which menu row this is, which decides its confirmation. */
  readonly row: MenuRow;
}

/**
 * Which bulk verb each secondary action is carried out as, or null where the bulk route carries
 * none. Total by type.
 */
const SECONDARY_BULK_VERB: Record<SecondaryAction, MonitorBulkVerb | null> = {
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
    verb: MonitorBulkVerb,
    scope: MonitorScope | null,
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
