import type { EntityMonitoringView, MonitorScope, WhisparrEntityKind } from "../wire";
import {
  CHANGE_DID_NOT_FINISH,
  INSTANCE_HOLDS_NO_SUCH_ENTRY,
  RUN_IS_RUNNING,
  RUN_IS_WAITING,
  WAITING_FOR_WHISPARR,
} from "../common/ui/copy";
import type { Press } from "../common/lib/pressLogic";
import { problemIn, type Run } from "../common/lib/run";
import type { Outcome } from "../common/ui/OutcomeLine";
import {
  monitoredScopeResult,
  SEARCHING_FOR_MONITORED_SCENES,
  scopeNeedsMonitoring,
  stoppedMonitoringResult,
} from "./monitoringCopy";
import { OFFERS_A_SCOPE_PAIR, type MonitorActionRoute } from "./monitorActionsLogic";
import type { MenuReason } from "./monitorMenuLogic";
import { describeRefusal, type Refused } from "../common/lib/refusalLogic";

/** Only a route that adds answers a refusal that names something. */
export interface MonitorActionAnswer {
  readonly refusal: Refused;
  readonly jobId?: string | null;
  /** Answered only by the routes that change the entity directly. */
  readonly present?: boolean | null;
  readonly monitored?: boolean;
  readonly scope?: MonitorScope | null;
}

export interface MonitorAction {
  readonly verb: MonitorActionRoute;
  /** Only monitor and scope send one. */
  readonly scope: MonitorScope | null;
  /**
   * Whether the last read already showed the state asked for. Seeing it after the press then says
   * nothing about the press.
   */
  readonly alreadyShown: boolean;
}

export type MonitorPress = Press<MonitorAction, MonitorActionAnswer>;

/** A verb that only starts a job or a search leaves no state to show. */
export function showsStateAskedFor(
  view: EntityMonitoringView | null,
  verb: MonitorActionRoute,
  scope: MonitorScope | null,
): boolean {
  if (view?.refusal.kind !== "none") return false;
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

/** A job that links files follows some changes, and no read shows whether that job was started. */
function tookFullEffect(
  { verb, scope, alreadyShown }: MonitorAction,
  view: EntityMonitoringView | null,
): boolean {
  const startsALinkingJob = verb === "monitor" || (verb === "scope" && scope === "allScenes");
  return !alreadyShown && !startsALinkingJob && showsStateAskedFor(view, verb, scope);
}

function directResult(
  verb: MonitorActionRoute,
  answer: MonitorActionAnswer,
  kind: WhisparrEntityKind,
): string | null {
  switch (verb) {
    case "monitor":
    case "scope": {
      if (answer.monitored !== true) return null;
      // A performer has no narrower scope, so its answer names none.
      const scope = answer.scope ?? (OFFERS_A_SCOPE_PAIR[kind] ? null : "allScenes");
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
  }: {
    readonly kind: WhisparrEntityKind;
    readonly view: EntityMonitoringView | null;
    readonly menuReason: MenuReason | null;
    readonly run: Run | null;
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
      if (answer.refusal.kind === "didNotReachWhisparr" && tookFullEffect(sent, view)) return null;
      return answeredNotice(sent.verb, answer, { kind, source: view?.source ?? null }, run);
    }
  }
}

/**
 * A direct change states what it left, unless the run it started ended with a problem. Any other
 * run is reported from its start.
 */
function answeredNotice(
  verb: MonitorActionRoute,
  answer: MonitorActionAnswer,
  about: { readonly kind: WhisparrEntityKind; readonly source: EntityMonitoringView["source"] },
  run: Run | null,
): Outcome | null {
  const refused = describeRefusal(answer.refusal, about, "action");
  if (refused !== null) return { mark: "problem", sentence: refused };

  // The scope route leaves the flag alone, so a studio that is not monitored stays so.
  if (verb === "scope" && answer.monitored === false) {
    return { mark: "problem", sentence: scopeNeedsMonitoring(about.kind) };
  }

  // The entity was removed in Whisparr after the page was read.
  if (verb === "unmonitor" && answer.present === false) {
    return { mark: "info", sentence: INSTANCE_HOLDS_NO_SUCH_ENTRY };
  }

  const result = directResult(verb, answer, about.kind);
  if (run === null || run.kind === "underWay") {
    if (result !== null) return { mark: "done", sentence: result };
    return run === null
      ? null
      : { mark: "busy", sentence: run.queued ? RUN_IS_WAITING : RUN_IS_RUNNING };
  }
  if (problemIn(run) !== null) return { mark: "problem", sentence: run.line };
  return result === null
    ? { mark: "info", sentence: run.line }
    : { mark: "done", sentence: result };
}
