import { describe, expect, it } from "vitest";

import type { SceneDetailView, SceneRefusalKind, WhisparrEntityState } from "../wire";
import { sceneDetail } from "../common/lib/testAnswers";
import type { Sent } from "../common/lib/testRoutes";
import { STATE_VOCABULARY } from "../common/ui/stateVocabularyLogic";
import {
  callerMayNotReach,
  COULD_NOT_REACH_WHISPARR,
  INSTANCE_ANSWER_WAS_TOO_LARGE_TO_READ,
  INSTANCE_OFFERS_NO_QUALITY_PROFILE,
  INSTANCE_OFFERS_NO_ROOT_FOLDER,
  INSTANCE_REFUSED,
  NO_AGREED_ROOT_FOR_THIS_ENTITY,
  NO_INSTANCE_CONNECTED,
  SCENE_SEARCH_IS_WITH_WHISPARR,
} from "../common/ui/copy";
import {
  actionLine,
  downloadNotice,
  fileLinkLine,
  fileNotice,
  sceneControls,
  sceneReadRefusal,
  type FileLinkOutcome,
  type SceneActionOutcome,
} from "./sceneControlLogic";

const EVERY_STATE = Object.keys(STATE_VOCABULARY) as WhisparrEntityState[];

function view(
  state: WhisparrEntityState,
  over: Partial<Omit<Sent<SceneDetailView>, "state">> = {},
): Sent<SceneDetailView> {
  return sceneDetail({ ...over, state });
}

const drawn = (answered: SceneDetailView) =>
  sceneControls(answered).controls.map(({ verb, variant }) => `${verb} ${variant}`);

describe("what each state offers", () => {
  it.each<[WhisparrEntityState, string[], boolean]>([
    ["notAdded", ["add primary"], true],
    ["unmonitored", ["monitor primary", "search ghost"], true],
    ["monitored", ["unmonitor ghost", "search ghost"], true],
    ["excluded", ["removeExclusion ghost"], false],
    ["statusUnknown", [], false],
  ])("a %s scene offers %j, and Exclude: %s", (state, controls, offersExclude) => {
    expect(drawn(view(state))).toEqual(controls);
    expect(sceneControls(view(state)).offersExclude).toBe(offersExclude);
  });

  it("gives the fill to Link my file while Whisparr lacks the file Cove has", () => {
    expect(drawn(view("unmonitored", { coveFileNotInWhisparr: true }))).toEqual([
      "monitor ghost",
      "search ghost",
    ]);
  });

  it("offers no search for a download that goes on, and one for a download that failed", () => {
    const during = (stage: "downloading" | "importBlocked" | "downloadFailed" | "importFailed") =>
      sceneControls(view("monitored", { download: { stage, percent: null } }));

    for (const stage of ["downloading", "importBlocked"] as const) {
      expect(during(stage).controls.map((control) => control.verb)).toEqual(["unmonitor"]);
      expect(during(stage).caption).toBeNull();
    }
    for (const stage of ["downloadFailed", "importFailed"] as const) {
      expect(during(stage).controls.map((control) => control.verb)).toEqual([
        "unmonitor",
        "search",
      ]);
    }
  });
});

describe("what the caption says a press can download", () => {
  it.each<[string, SceneDetailView, string | null]>([
    ["a scene not added", view("notAdded"), "Adding a scene downloads nothing."],
    [
      "a monitored scene whose file only Cove has",
      view("monitored", { coveFileNotInWhisparr: true }),
      "Search can download this scene again.",
    ],
    ["a monitored scene with no file", view("monitored"), "Search can download this scene."],
    [
      "a monitored scene whose profile upgrades",
      view("monitored", { qualityName: "WEBDL-1080p", cutoffName: "Bluray-1080p" }),
      "Search can download a better file, up to the quality in Upgrades until.",
    ],
    [
      "a monitored scene whose profile does not upgrade",
      view("monitored", { qualityName: "WEBDL-1080p" }),
      null,
    ],
    [
      "an unmonitored scene whose file only Cove has",
      view("unmonitored", { coveFileNotInWhisparr: true }),
      "Monitor and Search can download this scene again.",
    ],
    [
      "an unmonitored scene with no file",
      view("unmonitored"),
      "Monitor and Search can download this scene.",
    ],
    [
      "an unmonitored scene whose profile upgrades",
      view("unmonitored", { qualityName: "WEBDL-1080p", cutoffName: "Bluray-1080p" }),
      "Monitor and Search can download a better file, up to the quality in Upgrades until.",
    ],
  ])("%s", (_named, answered, caption) => {
    expect(sceneControls(answered).caption).toBe(caption);
  });
});

describe("the notice on a file Whisparr lacks", () => {
  it.each([
    [
      "monitored",
      "problem",
      "Whisparr downloads this scene again when your indexers offer it. Link your file to stop that.",
    ],
    [
      "unmonitored",
      "info",
      "Link it so that Whisparr knows you have this scene. Nothing is downloaded.",
    ],
  ] as const)("says what a missing file means on a %s scene", (state, tone, body) => {
    expect(fileNotice(view(state, { coveFileNotInWhisparr: true }), null)).toEqual({
      tone,
      text: { title: "Whisparr does not have your file", body },
    });
  });

  // Whisparr can keep the entry of a scene it excludes, so the read names the missing file there.
  it("is not drawn on an excluded scene", () => {
    expect(fileNotice(view("excluded", { coveFileNotInWhisparr: true }), null)).toBeNull();
  });
});

describe("the notice on a download", () => {
  it.each([
    ["importBlocked", "Finish the import in Whisparr's Activity → Queue."],
    ["importFailed", "The reason is in Whisparr's Activity → Queue."],
    ["downloadFailed", "The reason is in Whisparr's Activity → Queue."],
    ["warning", "The reason is in Whisparr's Activity → Queue."],
  ] as const)("sends a reader of %s to Whisparr's queue", (stage, sentence) => {
    expect(downloadNotice({ stage, percent: null })?.body).toContain(sentence);
  });

  it("is not drawn while the download goes on by itself", () => {
    expect(downloadNotice({ stage: "downloading", percent: 45 })).toBeNull();
  });
});

function pressed(over: Partial<SceneActionOutcome> = {}): SceneActionOutcome {
  return {
    verb: null,
    state: "statusUnknown",
    failed: false,
    refusal: null,
    goneChoice: null,
    libraryPath: null,
    source: null,
    searchIsWithWhisparr: false,
    ...over,
  };
}

describe("the line after a press", () => {
  it("says nothing until something has been pressed", () => {
    expect(actionLine(pressed())).toBeNull();
  });

  it("reports a verb with no answer ahead of anything it might have answered", () => {
    expect(
      actionLine(pressed({ failed: true, refusal: "instanceRefused", searchIsWithWhisparr: true })),
    ).toEqual({ sentence: "Cove could not finish the change. Try again.", failed: true });
  });

  it("confirms a search, and not as a failure", () => {
    expect(actionLine(pressed({ searchIsWithWhisparr: true }))).toEqual({
      sentence: SCENE_SEARCH_IS_WITH_WHISPARR,
      failed: false,
    });
  });

  it("does not say that nothing was changed for a search that Cove could not confirm", () => {
    expect(actionLine(pressed({ verb: "search", refusal: "none" }))).toEqual({
      sentence: "Whisparr accepted the search, but Cove could not confirm it.",
      failed: true,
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
    [
      "chosenRootFolderGone",
      "Any 1080p is no longer a root folder in Whisparr. Choose another in Settings → Extensions → Whisparr Sync.",
    ],
    ["whisparrHasNoEntryForScene", null],
    ["whisparrAlreadyHoldsThisScene", null],
    ["whisparrIsNotMonitoringThisScene", null],
    ["sceneIsExcluded", null],
    ["sceneIsNotExcluded", null],
    ["sceneIsAlreadyExcluded", null],
    ["sceneIsAlreadyInThatState", null],
  ])("states a %s refusal as %j", (refusal, sentence) => {
    const names = { goneChoice: "Any 1080p", libraryPath: "/archive" };
    expect(actionLine(pressed({ refusal, ...names }))).toEqual(
      sentence === null ? null : { sentence, failed: true },
    );
  });

  // Exclude can unmonitor the scene and then fail to exclude it.
  it("does not say that nothing was changed for a refused Exclude", () => {
    expect(actionLine(pressed({ verb: "exclude", refusal: "instanceRefused" }))).toEqual({
      sentence: "Whisparr refused the request. The reason is in Whisparr's System → Log Files.",
      failed: true,
    });
  });
});

describe("what a read's own refusal states", () => {
  it("states the read sentence for a refusal a read can answer", () => {
    expect(sceneReadRefusal("didNotReachWhisparr", null)).toBe(COULD_NOT_REACH_WHISPARR);
    expect(sceneReadRefusal("answerTooLargeToRead", null)).toBe(
      INSTANCE_ANSWER_WAS_TOO_LARGE_TO_READ,
    );
  });

  // A read changes nothing, so it cannot say that nothing was changed.
  it("does not speak of a change where Whisparr refused a read", () => {
    expect(sceneReadRefusal("instanceRefused", null)).toBe(
      "Whisparr refused the request. The reason is in Whisparr's System → Log Files.",
    );
  });

  it("states nothing for a healthy read, and for a refusal only a verb answers", () => {
    for (const kind of ["none", "instanceOffersNoRootFolder"] as const) {
      expect(sceneReadRefusal(kind, null), kind).toBeNull();
    }
  });
});

it("fills at most one control in any state", () => {
  for (const state of EVERY_STATE) {
    const filled = sceneControls(view(state)).controls.filter(
      (control) => control.variant === "primary",
    );
    expect(filled.length, state).toBeLessThanOrEqual(1);
  }
});

describe("the line after Link my file", () => {
  it.each<[string, Partial<FileLinkOutcome>, string | null, boolean]>([
    ["no press", {}, null, false],
    [
      "a press with no answer",
      { failed: true },
      "Cove could not finish the change. Try again.",
      true,
    ],
    ["a refused press", { refusal: "noInstanceConnected" }, NO_INSTANCE_CONNECTED, true],
    // The notice over the control says it.
    ["a run still going", { run: { state: "running" } }, null, false],
    [
      "a run that linked the file",
      { run: { state: "ended", tone: "info", line: "1 file linked." } },
      "1 file linked.",
      false,
    ],
    [
      "a run that left the file unlinked",
      { run: { state: "ended", tone: "problem", line: "No files were linked." } },
      "No files were linked.",
      true,
    ],
    [
      "a run that failed",
      { run: { state: "ended", tone: "failed", line: "No files were linked." } },
      "No files were linked.",
      true,
    ],
  ])("states %s", (_named, over, sentence, failed) => {
    expect(
      fileLinkLine({ failed: false, refusal: null, source: null, run: null, ...over }),
    ).toEqual(sentence === null ? null : { sentence, failed });
  });
});
