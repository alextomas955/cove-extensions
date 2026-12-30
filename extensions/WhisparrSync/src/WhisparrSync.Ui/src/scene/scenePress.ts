import type {
  MetadataSource,
  QualityProfileChoice,
  SceneActionResult,
  SceneDetailView,
  SceneLinkEnqueued,
  WhisparrEntityState,
} from "../wire";
import {
  CHANGE_DID_NOT_FINISH,
  JOB_WAITS_FOR_OTHERS,
  RUN_IS_RUNNING,
  RUN_IS_WAITING,
  SCENE_SEARCH_IS_WITH_WHISPARR,
  SCENE_SEARCH_NOT_CONFIRMED,
  type SceneVerb,
  searchWhilePaused,
  WAITING_FOR_WHISPARR,
  WHISPARR_REFUSED_THE_READ,
} from "../common/ui/copy";
import type { Press } from "../common/lib/press";
import { qualityProfileOutcome } from "../common/lib/qualityProfileOutcome";
import { describeRefusal } from "../common/lib/refusal";
import { problemIn, type Run } from "../common/lib/run";
import type { Outcome } from "../common/ui/OutcomeLine";
import { SCENE_LINK_MY_FILE, SCENE_LINKING, SCENE_PROFILE_USE } from "./sceneCopy";

export type SceneAsk = SceneVerb | { readonly profile: QualityProfileChoice };

export type ScenePress = Press<SceneAsk, SceneActionResult>;

export type LinkFilePress = Press<void, SceneLinkEnqueued>;

// The states that show a verb took effect. A search leaves the state as it was.
const STATES_ASKED_FOR: Record<SceneVerb, readonly WhisparrEntityState[]> = {
  add: ["unmonitored", "monitored"],
  monitor: ["monitored"],
  unmonitor: ["unmonitored"],
  search: [],
  exclude: ["excluded"],
  removeExclusion: ["notAdded", "unmonitored", "monitored"],
};

type ReadAgain = Pick<SceneDetailView, "state" | "source" | "qualityProfileId">;

function showsWhatWasAsked(ask: SceneAsk, { state, qualityProfileId }: ReadAgain): boolean {
  return typeof ask === "string"
    ? STATES_ASKED_FOR[ask].includes(state)
    : qualityProfileId === ask.profile.id;
}

const NOT_FINISHED: Outcome = { sentence: CHANGE_DID_NOT_FINISH, mark: "problem" };

/**
 * @param view the scene as it was read again after the press
 * @returns null where the tab already shows what the press did
 */
export function actionLine(press: ScenePress, view: ReadAgain, canResume: boolean): Outcome | null {
  switch (press.kind) {
    case "atRest":
    case "inFlight":
    // The setup and the account are read again after a refused press, and that reading says why.
    case "refused":
      return null;
    case "unanswered":
      return showsWhatWasAsked(press.sent, view) ? null : NOT_FINISHED;
    case "answered":
      if (press.answer.refusal.kind === "downloadsPaused") {
        return { sentence: searchWhilePaused(canResume), mark: "problem" };
      }
      return answeredLine(press.sent, press.answer, view);
  }
}

function answeredLine(ask: SceneAsk, answer: SceneActionResult, view: ReadAgain): Outcome | null {
  if (answer.refusal.kind === "didNotReachWhisparr" && showsWhatWasAsked(ask, view)) return null;
  const about = { kind: "scene", source: view.source } as const;
  if (typeof ask !== "string") {
    return qualityProfileOutcome(ask.profile, answer.refusal, about, SCENE_PROFILE_USE);
  }
  // Exclude can unmonitor the scene before Whisparr refuses to exclude it, so its refusal does not
  // say that nothing was changed.
  const refused =
    ask === "exclude" && answer.refusal.kind === "instanceRefused"
      ? WHISPARR_REFUSED_THE_READ
      : describeRefusal(answer.refusal, about, "action");
  if (refused !== null) return { sentence: refused, mark: "problem" };
  if (answer.searchIsWithWhisparr) {
    return { sentence: SCENE_SEARCH_IS_WITH_WHISPARR, mark: "done" };
  }
  return ask === "search" && answer.refusal.kind === "none"
    ? { sentence: SCENE_SEARCH_NOT_CONFIRMED, mark: "problem" }
    : null;
}

export interface LinkUnderWay {
  readonly sentence: string;
  readonly controlName: string;
  readonly reason: string;
}

export function linkUnderWay(run: Run | null): LinkUnderWay | null {
  if (run?.kind !== "underWay") return null;
  return run.queued
    ? {
        sentence: RUN_IS_WAITING,
        controlName: SCENE_LINK_MY_FILE,
        reason: JOB_WAITS_FOR_OTHERS,
      }
    : {
        sentence: RUN_IS_RUNNING,
        controlName: SCENE_LINKING,
        reason: WAITING_FOR_WHISPARR,
      };
}

export function fileLinkLine(
  press: LinkFilePress,
  run: Run | null,
  source: MetadataSource | null,
): Outcome | null {
  if (press.kind === "unanswered") return NOT_FINISHED;
  if (press.kind !== "answered") return null;
  const refused = describeRefusal(
    { kind: press.answer.refusal },
    { kind: "scene", source },
    "action",
  );
  if (refused !== null) return { sentence: refused, mark: "problem" };
  return run === null || run.kind === "underWay"
    ? null
    : { sentence: run.line, mark: problemIn(run) ?? "done" };
}
