/** Pure rules for what a press on the scene tab came to, and what its run is doing. */
import type {
  MetadataSource,
  SceneActionResult,
  SceneBatchVerb,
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
  WAITING_FOR_WHISPARR,
  WHISPARR_REFUSED_THE_READ,
} from "../common/ui/copy";
import type { Press } from "../common/lib/pressLogic";
import { describeRefusal } from "../common/lib/refusalLogic";
import { problemIn, type Run } from "../common/lib/run";
import type { Outcome } from "../common/ui/OutcomeLine";
import { SCENE_LINK_MY_FILE, SCENE_LINKING } from "./sceneCopy";

/** A press on one verb of the tab, which sends the verb alone. */
export type ScenePress = Press<SceneBatchVerb, SceneActionResult>;

export type LinkFilePress = Press<void, SceneLinkEnqueued>;

// The states that show a verb took effect. A search leaves the state as it was.
const STATES_ASKED_FOR: Record<SceneBatchVerb, readonly WhisparrEntityState[]> = {
  add: ["unmonitored", "monitored"],
  monitor: ["monitored"],
  unmonitor: ["unmonitored"],
  search: [],
  exclude: ["excluded"],
  removeExclusion: ["notAdded", "unmonitored", "monitored"],
};

const NOT_FINISHED: Outcome = { sentence: CHANGE_DID_NOT_FINISH, mark: "problem" };

/**
 * What the last press on a verb did, or null where the tab already shows it.
 *
 * @param view the scene as it was read again after the press
 */
export function actionLine(
  press: ScenePress,
  { state, source }: Pick<SceneDetailView, "state" | "source">,
): Outcome | null {
  switch (press.kind) {
    case "atRest":
    case "inFlight":
    // The setup and the account are read again after a refused press, and that reading says why.
    case "refused":
      return null;
    case "unanswered":
      return STATES_ASKED_FOR[press.sent].includes(state) ? null : NOT_FINISHED;
    case "answered":
      return answeredLine(press.sent, press.answer, state, source);
  }
}

function answeredLine(
  verb: SceneBatchVerb,
  answer: SceneActionResult,
  state: WhisparrEntityState,
  source: MetadataSource | null,
): Outcome | null {
  if (answer.refusal.kind === "didNotReachWhisparr" && STATES_ASKED_FOR[verb].includes(state)) {
    return null;
  }
  // Exclude can unmonitor the scene before Whisparr refuses to exclude it, so its refusal does not
  // say that nothing was changed.
  const refused =
    verb === "exclude" && answer.refusal.kind === "instanceRefused"
      ? WHISPARR_REFUSED_THE_READ
      : describeRefusal(answer.refusal, { kind: "scene", source }, "action");
  if (refused !== null) return { sentence: refused, mark: "problem" };
  if (answer.searchIsWithWhisparr) {
    return { sentence: SCENE_SEARCH_IS_WITH_WHISPARR, mark: "done" };
  }
  return verb === "search" && answer.refusal.kind === "none"
    ? { sentence: SCENE_SEARCH_NOT_CONFIRMED, mark: "problem" }
    : null;
}

/** How the tab reads while a Link my file run has not ended. */
export interface LinkUnderWay {
  readonly sentence: string;
  readonly controlName: string;
  /** Why the control cannot be pressed. */
  readonly reason: string;
}

/** What a Link my file run is doing, or null where none is under way. */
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

/**
 * What the last Link my file press produced. Its result stays once the notice is gone.
 *
 * @param run the run that press started, or null where it started none
 */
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
    : { sentence: run.line, mark: problemIn(run) === null ? "done" : "problem" };
}
