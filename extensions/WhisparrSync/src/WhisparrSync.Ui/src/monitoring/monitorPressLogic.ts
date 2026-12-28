import type {
  EntityMonitoringView,
  MonitorScope,
  QualityProfileChoice,
  WhisparrEntityKind,
} from "../wire";
import {
  CHANGE_DID_NOT_FINISH,
  INSTANCE_HOLDS_NO_SUCH_ENTRY,
  READS_PERFORMER_SCENES_FIRST,
  RUN_IS_RUNNING,
  RUN_IS_WAITING,
  WAITING_FOR_WHISPARR,
} from "../common/ui/copy";
import type { Press } from "../common/lib/pressLogic";
import { qualityProfileOutcome } from "../common/lib/qualityProfileOutcome";
import { problemIn, type Run } from "../common/lib/run";
import type { Outcome } from "../common/ui/OutcomeLine";
import {
  ENTITY_PROFILE_USE,
  monitoredScopeResult,
  NEW_RELEASES_WITHDRAWN,
  SEARCHING_FOR_MONITORED_SCENES,
  scopeNeedsMonitoring,
  stoppedMonitoringResult,
} from "./monitoringCopy";
import type { MonitorActionRoute } from "./monitorActionsLogic";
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

export type MonitorAsk =
  | {
      readonly verb: Exclude<MonitorActionRoute, "quality-profile">;
      /** Only monitor and scope send one. */
      readonly scope: MonitorScope | null;
    }
  | {
      readonly verb: "quality-profile";
      readonly scope: null;
      readonly profile: QualityProfileChoice;
    };

export type MonitorAction = MonitorAsk & {
  /**
   * Whether the last read already showed the state asked for. Seeing it after the press then says
   * nothing about the press.
   */
  readonly alreadyShown: boolean;
};

export type MonitorPress = Press<MonitorAction, MonitorActionAnswer>;

/** A verb that only starts a job or a search leaves no state to show. */
export function showsStateAskedFor(view: EntityMonitoringView | null, ask: MonitorAsk): boolean {
  if (view?.refusal.kind !== "none") return false;
  switch (ask.verb) {
    case "monitor":
    case "scope":
      return view.monitored && (ask.scope === null || view.scope === ask.scope);
    case "unmonitor":
      return !view.monitored;
    case "quality-profile":
      return view.qualityProfileId === ask.profile.id;
    default:
      return false;
  }
}

/** A job that links files follows some changes, and no read shows whether that job was started. */
function tookFullEffect(sent: MonitorAction, view: EntityMonitoringView | null): boolean {
  const { verb, scope, alreadyShown } = sent;
  const startsALinkingJob = verb === "monitor" || (verb === "scope" && scope === "allScenes");
  return !alreadyShown && !startsALinkingJob && showsStateAskedFor(view, sent);
}

function directResult(
  verb: MonitorActionRoute,
  answer: MonitorActionAnswer,
  kind: WhisparrEntityKind,
): string | null {
  switch (verb) {
    case "monitor":
    case "scope":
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

  // The answer is the state before the job, and the job says itself what it left.
  if (about.kind === "performer" && sent.scope === "futureScenes" && run !== null) {
    if (run.kind !== "underWay") return { mark: problemIn(run) ?? "done", sentence: run.line };
    return answer.monitored === true
      ? underWay(run.queued)
      : { mark: "busy", sentence: READS_PERFORMER_SCENES_FIRST };
  }

  // The scope route leaves the flag alone, so a studio that is not monitored stays so.
  if (verb === "scope" && answer.monitored === false) {
    return { mark: "problem", sentence: scopeNeedsMonitoring(about.kind) };
  }

  // Offered on an entity that is not monitored only while its new releases job is under way.
  if (verb === "unmonitor" && sent.alreadyShown) {
    return { mark: "done", sentence: NEW_RELEASES_WITHDRAWN };
  }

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
