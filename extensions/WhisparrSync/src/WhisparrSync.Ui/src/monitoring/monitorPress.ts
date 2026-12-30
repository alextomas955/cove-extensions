import type {
  EntityMonitoringView,
  MonitorScope,
  QualityProfileChoice,
  WhisparrEntityKind,
} from "../wire";
import {
  CHANGE_DID_NOT_FINISH,
  INSTANCE_HOLDS_NO_SUCH_ENTRY,
  RUN_IS_RUNNING,
  RUN_IS_WAITING,
  searchWhilePaused,
  WAITING_FOR_WHISPARR,
} from "../common/ui/copy";
import type { Press } from "../common/lib/press";
import { qualityProfileOutcome } from "../common/lib/qualityProfileOutcome";
import { problemIn, type Run } from "../common/lib/run";
import type { Outcome } from "../common/ui/OutcomeLine";
import {
  ENTITY_PROFILE_USE,
  monitoredScopeResult,
  SEARCHING_FOR_MONITORED_SCENES,
  SEARCH_NAME_REMOVED,
  searchNameSaved,
  stoppedMonitoringResult,
} from "./monitoringCopy";
import type { MonitorActionRoute } from "./monitorActions";
import type { MenuReason } from "./monitorMenu";
import { describeRefusal, type Refused } from "../common/lib/refusal";

/** Only a route that adds answers a refusal that names something. */
export interface MonitorActionAnswer {
  readonly refusal: Refused;
  readonly jobId?: string | null;
  /** Answered only by the routes that change the entity directly. */
  readonly present?: boolean | null;
  readonly monitored?: boolean;
  readonly scope?: MonitorScope | null;
}

/** The routes that are sent nothing the user chose in a panel or a dialog. */
export type PlainActionRoute = Exclude<MonitorActionRoute, "quality-profile" | "search-name">;

export type MonitorAsk =
  | {
      readonly verb: PlainActionRoute;
      /** Only monitor sends one. */
      readonly scope: MonitorScope | null;
    }
  | {
      readonly verb: "quality-profile";
      readonly scope: null;
      readonly profile: QualityProfileChoice;
    }
  | {
      readonly verb: "search-name";
      readonly scope: null;
      /** Blank removes the one the studio has. */
      readonly name: string;
    };

export type MonitorAction = MonitorAsk & {
  /**
   * Whether the last read already showed the state asked for. Seeing it after the press then says
   * nothing about the press.
   */
  readonly alreadyShown: boolean;
};

export type MonitorPress = Press<MonitorAction, MonitorActionAnswer>;

/**
 * No read shows whether a job or a search was started. Monitor also starts a job, which links files.
 */
export function showsStateAskedFor(view: EntityMonitoringView | null, ask: MonitorAsk): boolean {
  if (view?.refusal.kind !== "none") return false;
  switch (ask.verb) {
    case "unmonitor":
      return !view.monitored;
    case "quality-profile":
      return view.qualityProfileId === ask.profile.id;
    case "search-name":
      return view.searchName === ask.name;
    default:
      return false;
  }
}

function tookFullEffect(sent: MonitorAction, view: EntityMonitoringView | null): boolean {
  return !sent.alreadyShown && showsStateAskedFor(view, sent);
}

/** Whether the change is in Whisparr, by its own answer or by the read after it. */
export function isMade(press: MonitorPress, view: EntityMonitoringView | null): boolean {
  switch (press.kind) {
    case "answered":
      return press.answer.refusal.kind === "none" || tookFullEffect(press.sent, view);
    case "unanswered":
      return tookFullEffect(press.sent, view);
    default:
      return false;
  }
}

function directResult(
  verb: MonitorActionRoute,
  answer: MonitorActionAnswer,
  kind: WhisparrEntityKind,
): string | null {
  switch (verb) {
    case "monitor":
      return answer.monitored === true && answer.scope != null
        ? monitoredScopeResult(answer.scope)
        : null;
    case "unmonitor":
      return answer.monitored === false ? stoppedMonitoringResult(kind) : null;
    case "search-all-monitored":
      return SEARCHING_FOR_MONITORED_SCENES;
    default:
      return null;
  }
}

// The page shows no search name, so a change that only the read shows is stated too.
function searchNameNotice(press: MonitorPress, view: EntityMonitoringView | null): Outcome | null {
  if (press.kind === "atRest" || press.sent.verb !== "search-name" || !isMade(press, view)) {
    return null;
  }
  const changed = press.sent.name;
  return {
    mark: "done",
    sentence: changed === "" ? SEARCH_NAME_REMOVED : searchNameSaved(changed),
  };
}

/**
 * @param menuReason what the menu states. A refused press reads the setup and the account again, so
 * this says why Cove did not take it
 */
export function controlNotice(
  press: MonitorPress,
  {
    kind,
    view,
    menuReason,
    run,
    canResume,
  }: {
    readonly kind: WhisparrEntityKind;
    readonly view: EntityMonitoringView | null;
    readonly menuReason: MenuReason | null;
    readonly run: Run | null;
    readonly canResume: boolean;
  },
): Outcome | null {
  const renamed = searchNameNotice(press, view);
  if (renamed !== null) return renamed;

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
      if (answer.refusal.kind === "didNotReachWhisparr" && tookFullEffect(sent, view)) return null;
      if (answer.refusal.kind === "downloadsPaused") {
        return { mark: "problem", sentence: searchWhilePaused(canResume) };
      }
      return answeredNotice(sent, answer, { kind, source: view?.source ?? null }, run);
    }
  }
}

function underWay(queued: boolean): Outcome {
  return { mark: "busy", sentence: queued ? RUN_IS_WAITING : RUN_IS_RUNNING };
}

/**
 * A direct change states what it left, unless the run it started ended with a problem. Any other
 * run is reported from its start.
 */
function answeredNotice(
  sent: MonitorAction,
  answer: MonitorActionAnswer,
  about: { readonly kind: WhisparrEntityKind; readonly source: EntityMonitoringView["source"] },
  run: Run | null,
): Outcome | null {
  if (sent.verb === "quality-profile") {
    return qualityProfileOutcome(sent.profile, answer.refusal, about, ENTITY_PROFILE_USE);
  }

  const { verb } = sent;
  const refused = describeRefusal(answer.refusal, about, "action");
  if (refused !== null) return { mark: "problem", sentence: refused };

  // The entity was removed in Whisparr after the page was read.
  if (verb === "unmonitor" && answer.present === false) {
    return { mark: "info", sentence: INSTANCE_HOLDS_NO_SUCH_ENTRY };
  }

  return resultNotice(directResult(verb, answer, about.kind), run);
}

function resultNotice(result: string | null, run: Run | null): Outcome | null {
  if (run === null || run.kind === "underWay") {
    if (result !== null) return { mark: "done", sentence: result };
    return run === null ? null : underWay(run.queued);
  }
  if (problemIn(run) !== null) return { mark: "problem", sentence: run.line };
  return result === null
    ? { mark: "info", sentence: run.line }
    : { mark: "done", sentence: result };
}
