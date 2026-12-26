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
import { NO_INSTANCE_CONNECTED, SCENE_SEARCH_IS_WITH_WHISPARR } from "../common/ui/copy";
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

  // Whisparr can carry out a verb whose answer never arrived.
  it.each([
    ["add", "notAdded", "unmonitored"],
    ["add", "notAdded", "monitored"],
    ["monitor", "unmonitored", "monitored"],
    ["unmonitor", "monitored", "unmonitored"],
    ["exclude", "unmonitored", "excluded"],
    ["removeExclusion", "excluded", "notAdded"],
  ] as const)(
    "says that a %s with no answer did not finish on a scene that is %s, and nothing once it is %s",
    (verb, before, after) => {
      for (const press of [
        { kind: "unanswered", sent: verb } as const,
        answered(verb, { refusal: "didNotReachWhisparr" }),
      ]) {
        expect(actionLine(press, view(before))).toEqual(NOT_FINISHED);
        expect(actionLine(press, view(after))).toBeNull();
      }
    },
  );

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

  it("states a refused verb with what the refusal names", () => {
    const over = { refusal: "noRootFolderInThisLibraryPath", libraryPath: "/archive" } as const;

    expect(actionLine(answered("add", over), view("statusUnknown"))).toEqual({
      sentence:
        "Whisparr has no root folder for /archive. Add one in Whisparr's Settings → Media Management.",
      mark: "problem",
    });
    // The read that follows the verb puts this state on the tab.
    expect(
      actionLine(answered("add", { refusal: "sceneIsExcluded" }), view("excluded")),
    ).toBeNull();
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
