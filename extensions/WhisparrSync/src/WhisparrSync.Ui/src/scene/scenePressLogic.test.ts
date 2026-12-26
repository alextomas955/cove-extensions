import { describe, expect, it } from "vitest";

import type {
  SceneActionResult,
  SceneBatchVerb,
  SceneDetailView,
  SceneRefusalKind,
  WhisparrEntityState,
} from "../wire";
import type { FollowedRun } from "../common/lib/runReport";
import type { Outcome } from "../common/ui/OutcomeLine";
import { sceneDetail } from "../common/lib/testAnswers";
import type { Sent } from "../common/lib/testRoutes";
import {
  callerMayNotReach,
  INSTANCE_ANSWER_WAS_TOO_LARGE_TO_READ,
  INSTANCE_OFFERS_NO_QUALITY_PROFILE,
  INSTANCE_OFFERS_NO_ROOT_FOLDER,
  INSTANCE_REFUSED,
  NO_AGREED_ROOT_FOR_THIS_ENTITY,
  NO_INSTANCE_CONNECTED,
  SCENE_SEARCH_IS_WITH_WHISPARR,
} from "../common/ui/copy";
import { actionLine, fileLinkLine, type LinkFilePress, type ScenePress } from "./scenePressLogic";

function view(
  state: WhisparrEntityState,
  over: Partial<Omit<Sent<SceneDetailView>, "state">> = {},
): Sent<SceneDetailView> {
  return sceneDetail({ ...over, state });
}

/** A press on `verb` that the server answered. */
function answered(verb: SceneBatchVerb, over: Partial<SceneActionResult> = {}): ScenePress {
  return {
    kind: "answered",
    sent: verb,
    answer: {
      refusal: "none",
      searchIsWithWhisparr: false,
      goneQualityProfile: null,
      libraryPath: null,
      ...over,
    },
  };
}

const NOT_FINISHED = { sentence: "Cove could not finish the change. Try again.", mark: "problem" };

describe("the line after a press", () => {
  // The reading that follows a refused press says why it was refused.
  it.each<ScenePress>([
    { kind: "atRest" },
    { kind: "inFlight", sent: "exclude" },
    { kind: "refused", sent: "exclude", by: "setup" },
  ])("says nothing for %o", (press) => {
    expect(actionLine(press, view("unmonitored"))).toBeNull();
  });

  it("says that a verb with no answer did not finish, unless the scene is in the state it asked for", () => {
    const press = { kind: "unanswered", sent: "exclude" } as const;

    expect(actionLine(press, view("unmonitored"))).toEqual(NOT_FINISHED);
    expect(actionLine(press, view("excluded"))).toBeNull();
  });

  it("confirms a search, and not as a failure", () => {
    expect(
      actionLine(answered("search", { searchIsWithWhisparr: true }), view("monitored")),
    ).toEqual({ sentence: SCENE_SEARCH_IS_WITH_WHISPARR, mark: "done" });
  });

  it("does not say that nothing was changed for a search that Cove could not confirm", () => {
    expect(actionLine(answered("search"), view("monitored"))).toEqual({
      sentence: "Whisparr accepted the search, but Cove could not confirm it.",
      mark: "problem",
    });
  });

  // The read that follows every verb puts the state the nulls name on the tab.
  it.each<[SceneRefusalKind, string | null]>([
    ["none", null],
    ["noInstanceConnected", NO_INSTANCE_CONNECTED],
    ["callerMayNotReachThisScene", callerMayNotReach("scene")],
    [
      "noIdentityInThisNamespace",
      'This video has no ID from the metadata source Whisparr uses. Add it under "Remote IDs" on the video\'s Edit tab.',
    ],
    ["didNotReachWhisparr", "Cove could not finish the change. Try again."],
    ["instanceRefused", INSTANCE_REFUSED],
    ["answerTooLargeToRead", INSTANCE_ANSWER_WAS_TOO_LARGE_TO_READ],
    ["instanceOffersNoQualityProfile", INSTANCE_OFFERS_NO_QUALITY_PROFILE],
    ["instanceOffersNoRootFolder", INSTANCE_OFFERS_NO_ROOT_FOLDER],
    ["noAgreedRootForThisEntity", NO_AGREED_ROOT_FOR_THIS_ENTITY],
    [
      "noRootFolderInThisLibraryPath",
      "Whisparr has no root folder for /archive. Add one in Whisparr's Settings → Media Management.",
    ],
    [
      "chosenQualityProfileGone",
      "Any 1080p is no longer in Whisparr. Choose another quality profile in Settings → Extensions → Whisparr Sync.",
    ],
    ["whisparrHasNoEntryForScene", null],
    ["whisparrAlreadyHoldsThisScene", null],
    ["whisparrIsNotMonitoringThisScene", null],
    ["sceneIsExcluded", null],
    ["sceneIsNotExcluded", null],
    ["sceneIsAlreadyExcluded", null],
    ["sceneIsAlreadyInThatState", null],
  ])("states a %s refusal as %j", (refusal, sentence) => {
    const names = { goneQualityProfile: "Any 1080p", libraryPath: "/archive" };
    expect(actionLine(answered("add", { refusal, ...names }), view("statusUnknown"))).toEqual(
      sentence === null ? null : { sentence, mark: "problem" },
    );
  });

  // Exclude can unmonitor the scene and then fail to exclude it.
  it("does not say that nothing was changed for a refused Exclude", () => {
    expect(
      actionLine(answered("exclude", { refusal: "instanceRefused" }), view("unmonitored")),
    ).toEqual({
      sentence: "Whisparr refused the request. The reason is in Whisparr's System → Log Files.",
      mark: "problem",
    });
  });
});

describe("the line after Link my file", () => {
  const linked = (refusal: SceneRefusalKind = "none"): LinkFilePress => ({
    kind: "answered",
    sent: undefined,
    answer: { jobId: null, refusal },
  });

  it.each<[string, LinkFilePress, FollowedRun | null, Outcome["mark"] | null, string | null]>([
    ["no press", { kind: "atRest" }, null, null, null],
    [
      "a press with no answer",
      { kind: "unanswered", sent: undefined },
      null,
      "problem",
      "Cove could not finish the change. Try again.",
    ],
    ["a refused press", linked("noInstanceConnected"), null, "problem", NO_INSTANCE_CONNECTED],
    // The notice over the control says it.
    ["a run still going", linked(), { state: "running" }, null, null],
    [
      "a run that linked the file",
      linked(),
      { state: "ended", tone: "info", line: "1 file linked." },
      "done",
      "1 file linked.",
    ],
    [
      "a run that left the file unlinked",
      linked(),
      { state: "ended", tone: "problem", line: "No files were linked." },
      "problem",
      "No files were linked.",
    ],
    [
      "a run that failed",
      linked(),
      { state: "ended", tone: "failed", line: "No files were linked." },
      "problem",
      "No files were linked.",
    ],
  ])("states %s", (_named, press, run, mark, sentence) => {
    expect(fileLinkLine(press, run, null)).toEqual(sentence === null ? null : { mark, sentence });
  });
});
