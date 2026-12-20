import { describe, expect, it } from "vitest";

import type { SceneRefusalKind, WhisparrEntityState } from "../wire";
import { STATE_VOCABULARY } from "../common/ui/stateVocabularyLogic";
import {
  ACTION_DID_NOT_REACH_WHISPARR,
  callerMayNotReach,
  COULD_NOT_REACH_WHISPARR,
  INSTANCE_OFFERS_NO_QUALITY_PROFILE,
  INSTANCE_OFFERS_NO_ROOT_FOLDER,
  INSTANCE_REFUSED,
  NO_AGREED_ROOT_FOR_THIS_ENTITY,
  NO_INSTANCE_CONNECTED,
  RUN_DID_NOT_FINISH,
  RUN_FINISHED,
  RUN_STARTED,
  SCENE_IS_ALREADY_IN_WHISPARR,
  SCENE_IS_ON_THE_EXCLUSION_LIST,
  SCENE_NEEDS_AN_ENTRY,
  SCENE_SEARCH_IS_WITH_WHISPARR,
  statusNotRead,
  VERB_LABEL,
  WAITING_FOR_WHISPARR,
} from "../common/ui/copy";
import {
  deriveFileLink,
  deriveSceneControls,
  sceneReadRefusal,
  type FileLinkInput,
  type SceneControlInput,
} from "./sceneControlLogic";

// The views built here name no source, so a missing link names none either.
const NO_LINK_FROM_AN_UNNAMED_SOURCE =
  'Cove has no ID for this scene from the metadata source Whisparr uses. Add it under "Remote IDs" on the video\'s Edit tab.';

const SCENE_NOT_READ = statusNotRead("scene");

const EVERY_STATE = Object.keys(STATE_VOCABULARY) as WhisparrEntityState[];

function input(
  state: WhisparrEntityState,
  over: Partial<Omit<SceneControlInput, "view">> = {},
  coveFileNotInWhisparr = false,
): SceneControlInput {
  return {
    view: {
      refusal: "none",
      qualityName: null,
      qualityProfileName: null,
      cutoffName: null,
      profileReadDidNotComplete: false,
      source: null,
      coveFileNotInWhisparr,
      state,
    },
    acting: false,
    actionFailed: false,
    actionRefusal: null,
    searchIsWithWhisparr: false,
    setupReason: null,
    ...over,
  };
}

const labels = (state: WhisparrEntityState, over?: Partial<Omit<SceneControlInput, "view">>) =>
  deriveSceneControls(input(state, over)).controls.map((control) => control.label);

const reasons = (state: WhisparrEntityState, over?: Partial<Omit<SceneControlInput, "view">>) =>
  deriveSceneControls(input(state, over)).controls.map((control) => control.reason);

const verbs = (state: WhisparrEntityState) =>
  deriveSceneControls(input(state)).controls.map((control) => control.verb);

const primaries = (state: WhisparrEntityState) =>
  deriveSceneControls(input(state))
    .controls.filter((control) => control.variant === "primary")
    .map((control) => control.key);

describe("a scene the instance does not hold", () => {
  it("offers the add control with the accent fill and nothing to hear", () => {
    expect(deriveSceneControls(input("notAdded")).controls[0]).toEqual({
      key: "add",
      label: VERB_LABEL.add,
      variant: "primary",
      reason: null,
      verb: "add",
    });
  });

  it("stops monitor and search and leaves exclude open", () => {
    expect(reasons("notAdded")).toEqual([null, SCENE_NEEDS_AN_ENTRY, SCENE_NEEDS_AN_ENTRY, null]);
    expect(labels("notAdded")).toEqual([
      VERB_LABEL.add,
      VERB_LABEL.monitor,
      VERB_LABEL.search,
      VERB_LABEL.exclude,
    ]);
  });

  it("states the reason it stops two controls for once, over the two", () => {
    const controls = deriveSceneControls(input("notAdded"));
    expect(controls.sharedReason).toBe(SCENE_NEEDS_AN_ENTRY);
    expect(controls.affectedControls).toBe(2);
  });
});

describe("a scene the instance holds and is not monitoring", () => {
  it("puts the accent fill on monitor and leaves the search open", () => {
    expect(primaries("unmonitored")).toEqual(["monitor"]);
    expect(reasons("unmonitored")).toEqual([SCENE_IS_ALREADY_IN_WHISPARR, null, null, null]);
  });
});

describe("a scene the instance monitors", () => {
  it("carries no accent fill, because every enabled control is a retreat or a spend", () => {
    expect(primaries("monitored")).toEqual([]);
  });

  it("names the unmonitoring half and leaves search and exclude open", () => {
    expect(labels("monitored")).toEqual([
      VERB_LABEL.add,
      VERB_LABEL.unmonitor,
      VERB_LABEL.search,
      VERB_LABEL.exclude,
    ]);
    expect(reasons("monitored")).toEqual([SCENE_IS_ALREADY_IN_WHISPARR, null, null, null]);
    expect(verbs("monitored")).toEqual(["add", "unmonitor", "search", "exclude"]);
  });
});

describe("a scene on the instance's exclusion list", () => {
  it("becomes the removing half, with no accent fill, and stops the other three", () => {
    expect(deriveSceneControls(input("excluded")).controls[3]).toEqual({
      key: "exclude",
      label: VERB_LABEL.removeExclusion,
      variant: "ghost",
      reason: null,
      verb: "removeExclusion",
    });
    expect(primaries("excluded")).toEqual([]);
    expect(reasons("excluded")).toEqual([
      SCENE_IS_ON_THE_EXCLUSION_LIST,
      SCENE_IS_ON_THE_EXCLUSION_LIST,
      SCENE_IS_ON_THE_EXCLUSION_LIST,
      null,
    ]);
  });

  it("states the reason it stops three controls for once, over the three", () => {
    const controls = deriveSceneControls(input("excluded"));
    expect(controls.sharedReason).toBe(SCENE_IS_ON_THE_EXCLUSION_LIST);
    expect(controls.affectedControls).toBe(3);
  });

  it("never shows both labels of the one exclusion control", () => {
    expect(labels("excluded")).not.toContain(VERB_LABEL.exclude);
    expect(labels("monitored")).not.toContain(VERB_LABEL.removeExclusion);
  });
});

describe("a scene whose state was not established", () => {
  it("stops all four, each carrying a reason of its own, and fills none", () => {
    expect(reasons("statusUnknown")).toEqual([
      SCENE_NOT_READ,
      SCENE_NOT_READ,
      SCENE_NOT_READ,
      SCENE_NOT_READ,
    ]);
    expect(primaries("statusUnknown")).toEqual([]);
  });

  it("states that reason once, over all four, where a reader sees it without hovering", () => {
    const controls = deriveSceneControls(input("statusUnknown"));
    expect(controls.sharedReason).toBe(SCENE_NOT_READ);
    expect(controls.affectedControls).toBe(4);
  });
});

describe("a refusal is stated in one place", () => {
  it("states a reason two or more controls share once, through the notice", () => {
    for (const kind of ["noInstanceConnected", "noIdentityInThisNamespace"] as const) {
      const controls = deriveSceneControls(input("monitored", { actionRefusal: kind }));
      expect(controls.affectedControls).toBe(4);
      expect(controls.sharedReason).toBe(
        kind === "noInstanceConnected" ? NO_INSTANCE_CONNECTED : NO_LINK_FROM_AN_UNNAMED_SOURCE,
      );
      expect(
        controls.controls.map((control) => control.reason),
        "a shared reason was repeated on the controls the notice already speaks for",
      ).toEqual([SCENE_IS_ALREADY_IN_WHISPARR, null, null, null]);
    }
  });

  // A refusal held as Add's reason outlived the press, so the "try again" it states could not be
  // followed.
  it.each([
    ["instanceOffersNoRootFolder", INSTANCE_OFFERS_NO_ROOT_FOLDER],
    ["instanceOffersNoQualityProfile", INSTANCE_OFFERS_NO_QUALITY_PROFILE],
    ["noAgreedRootForThisEntity", NO_AGREED_ROOT_FOR_THIS_ENTITY],
    ["callerMayNotReachThisScene", callerMayNotReach("scene")],
  ] as const)(
    "states %s beneath the controls and leaves every control as it was",
    (kind, sentence) => {
      const controls = deriveSceneControls(input("notAdded", { actionRefusal: kind }));

      expect(controls.statusLine).toEqual({ sentence, failed: true });
      expect(controls.sharedReason).toBe(SCENE_NEEDS_AN_ENTRY);
      expect(reasons("notAdded", { actionRefusal: kind })).toEqual(reasons("notAdded"));
    },
  );
});

describe("a verb in flight", () => {
  it("states the waiting reason on all four controls in every state, so none is pressable mid-flight", () => {
    for (const state of EVERY_STATE) {
      expect(reasons(state, { acting: true }), state).toEqual([
        WAITING_FOR_WHISPARR,
        WAITING_FOR_WHISPARR,
        WAITING_FOR_WHISPARR,
        WAITING_FOR_WHISPARR,
      ]);
    }
  });
});

describe("the status line after a press", () => {
  it("says nothing until something has been pressed", () => {
    expect(deriveSceneControls(input("monitored")).statusLine).toBeNull();
  });

  it("reports a verb that never arrived ahead of anything it might have answered", () => {
    expect(
      deriveSceneControls(
        input("monitored", {
          actionFailed: true,
          actionRefusal: "instanceRefused",
          searchIsWithWhisparr: true,
        }),
      ).statusLine,
    ).toEqual({ sentence: ACTION_DID_NOT_REACH_WHISPARR, failed: true });
  });

  it("reports an instance that answered and declined, in the failure tone", () => {
    expect(
      deriveSceneControls(input("monitored", { actionRefusal: "instanceRefused" })).statusLine,
    ).toEqual({ sentence: INSTANCE_REFUSED, failed: true });
  });

  it("confirms a search only that the instance holds it, and not as a failure", () => {
    expect(
      deriveSceneControls(input("monitored", { searchIsWithWhisparr: true })).statusLine,
    ).toEqual({ sentence: SCENE_SEARCH_IS_WITH_WHISPARR, failed: false });
  });

  it("returns the controls to enabled after a failure, so a failure is retryable", () => {
    expect(reasons("monitored", { actionFailed: true })).toEqual([
      SCENE_IS_ALREADY_IN_WHISPARR,
      null,
      null,
      null,
    ]);
  });
});

describe("the control set covers the vocabulary and fills at most one control", () => {
  it("answers the primary variant for at most one control in any state", () => {
    for (const state of EVERY_STATE) {
      expect(primaries(state).length, state).toBeLessThanOrEqual(1);
    }
  });

  it("never fills the search control and never fills the excluding half", () => {
    const filled = EVERY_STATE.flatMap((state) => [...primaries(state)]);

    expect(
      filled,
      "a search spends indexer traffic and disk, so its fill invites the press",
    ).not.toContain("search");
    for (const state of EVERY_STATE) {
      const { controls } = deriveSceneControls(input(state));
      expect(
        controls.some(
          (control) => control.variant === "primary" && control.label === VERB_LABEL.exclude,
        ),
        state,
      ).toBe(false);
    }
  });

  it("names the same four controls in every state", () => {
    for (const state of EVERY_STATE) {
      expect(
        deriveSceneControls(input(state)).controls.map((control) => control.key),
        state,
      ).toEqual(["add", "monitor", "search", "exclude"]);
    }
  });
});

describe("what a read's own refusal states", () => {
  it("states the read sentence for a refusal a read can answer, over all four surfaces", () => {
    expect(sceneReadRefusal("didNotReachWhisparr", null)).toEqual({
      sentence: COULD_NOT_REACH_WHISPARR,
      affectedControls: 4,
    });
  });

  it("states nothing for a healthy read, and for a refusal only a verb answers", () => {
    for (const kind of ["none", "instanceOffersNoRootFolder"] as const) {
      expect(sceneReadRefusal(kind, null), kind).toEqual({ sentence: null, affectedControls: 0 });
    }
  });
});

describe("the four controls between them", () => {
  it("carry out every verb", () => {
    const verbs = EVERY_STATE.flatMap((state) =>
      deriveSceneControls(input(state)).controls.map((control) => control.verb),
    );

    expect(new Set(verbs).size).toBe(6);
  });
});

// Transcribed by hand from the server's enum. A list computed from the generated module would
// agree with it whatever it says.
const EVERY_REFUSAL: readonly SceneRefusalKind[] = [
  "none",
  "noInstanceConnected",
  "callerMayNotReachThisScene",
  "noIdentityInThisNamespace",
  "severalIdentitiesInThisNamespace",
  "didNotReachWhisparr",
  "instanceRefused",
  "instanceOffersNoQualityProfile",
  "instanceOffersNoRootFolder",
  "noAgreedRootForThisEntity",
  "whisparrHasNoEntryForScene",
  "whisparrAlreadyHoldsThisScene",
  "whisparrIsNotMonitoringThisScene",
  "sceneIsExcluded",
  "sceneIsNotExcluded",
  "sceneIsAlreadyExcluded",
];

describe("every refusal the server can answer reaches somewhere", () => {
  it("leaves no member with a place and no sentence, or a sentence and no place", () => {
    for (const kind of EVERY_REFUSAL) {
      const controls = deriveSceneControls(input("monitored", { actionRefusal: kind }));
      const stated = controls.sharedReason !== null || controls.statusLine !== null;

      // The members naming a state say nothing of their own: the re-read that follows every verb
      // puts that state on the chip and on the control reasons.
      const theFactsSayIt = [
        "none",
        "whisparrHasNoEntryForScene",
        "whisparrAlreadyHoldsThisScene",
        "whisparrIsNotMonitoringThisScene",
        "sceneIsExcluded",
        "sceneIsNotExcluded",
        "sceneIsAlreadyExcluded",
      ].includes(kind);

      expect(stated, kind).toBe(!theFactsSayIt);
    }
  });
});

describe("the Link my file control", () => {
  function linking(over: Partial<FileLinkInput> = {}): FileLinkInput {
    return {
      view: input("monitored").view,
      acting: false,
      failed: false,
      refusal: null,
      run: null,
      setupReason: null,
      ...over,
    };
  }

  it.each<[string, Partial<FileLinkInput>, string | null, boolean]>([
    ["no press", {}, null, false],
    ["a press that never arrived", { failed: true }, ACTION_DID_NOT_REACH_WHISPARR, true],
    ["a refused press", { refusal: "noInstanceConnected" }, NO_INSTANCE_CONNECTED, true],
    ["a run still going", { run: { state: "running" } }, RUN_STARTED, false],
    [
      "a run that finished with no summary",
      { run: { state: "completed", summary: null } },
      RUN_FINISHED,
      false,
    ],
    [
      "a run that finished with its summary",
      { run: { state: "completed", summary: "1 linked." } },
      "1 linked.",
      false,
    ],
    ["a run that stopped", { run: { state: "stopped" } }, RUN_DID_NOT_FINISH, true],
  ])("states %s beneath it", (_named, over, sentence, failed) => {
    expect(deriveFileLink(linking(over)).statusLine).toEqual(
      sentence === null ? null : { sentence, failed },
    );
  });

  it.each([
    [
      "monitored",
      "Whisparr has no file for this scene, but Cove has one. Whisparr downloads the scene when your indexers offer it. Select Link my file to stop this.",
    ],
    [
      "unmonitored",
      "Whisparr has no file for this scene, but Cove has one. Select Link my file to give Whisparr the file.",
    ],
  ] as const)("warns of the file on a %s scene in that state's words", (state, sentence) => {
    expect(deriveFileLink(linking({ view: input(state, {}, true).view })).warning).toBe(sentence);
  });

  it("leaves the four controls unfilled while it is offered", () => {
    for (const state of EVERY_STATE) {
      const controls = deriveSceneControls(input(state, {}, true)).controls;
      expect(
        controls.filter((control) => control.variant === "primary"),
        state,
      ).toEqual([]);
    }
  });

  it("cannot be pressed again while its run is going", () => {
    expect(deriveFileLink(linking({ run: { state: "running" } })).reason).toBe(
      WAITING_FOR_WHISPARR,
    );
    expect(deriveFileLink(linking({ run: { state: "stopped" } })).reason).toBeNull();
  });
});
