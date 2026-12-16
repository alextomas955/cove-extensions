import { describe, expect, it } from "vitest";

import type { SceneRefusalKind, WhisparrEntityState } from "../wire";
import { STATE_VOCABULARY } from "../common/ui/stateVocabularyLogic";
import {
  ACTION_DID_NOT_REACH_WHISPARR,
  INSTANCE_OFFERS_NO_QUALITY_PROFILE,
  INSTANCE_OFFERS_NO_ROOT_FOLDER,
  INSTANCE_REFUSED,
  MONITOR_IN_WHISPARR,
  MONITORING_COULD_NOT_BE_READ,
  NO_INSTANCE_CONNECTED,
  RUN_DID_NOT_FINISH,
  RUN_FINISHED,
  RUN_STARTED,
  SCENE_ADD,
  SCENE_EXCLUDE,
  SCENE_IS_ALREADY_IN_WHISPARR,
  SCENE_IS_ON_THE_EXCLUSION_LIST,
  SCENE_MONITOR_NEEDS_AN_ENTRY,
  SCENE_REMOVE_EXCLUSION,
  SCENE_SEARCH,
  SCENE_SEARCH_IS_WITH_WHISPARR,
  SCENE_SEARCH_NEEDS_AN_ENTRY,
  UNMONITOR_IN_WHISPARR,
  WAITING_FOR_WHISPARR,
  WHISPARR_STATUS_COULD_NOT_BE_READ,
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
  "Cove has no link for this scene from the source your Whisparr uses. Link it to that source in Cove first.";

const EVERY_STATE = Object.keys(STATE_VOCABULARY) as WhisparrEntityState[];

function input(
  state: WhisparrEntityState,
  over: Partial<Omit<SceneControlInput, "view">> = {},
): SceneControlInput {
  return {
    view: {
      refusal: "none",
      qualityName: null,
      qualityProfileName: null,
      cutoffName: null,
      profileReadDidNotComplete: false,
      source: null,
      coveFileNotInWhisparr: false,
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
      label: SCENE_ADD,
      variant: "primary",
      reason: null,
      verb: "add",
    });
  });

  it("stops monitor and search, each in its own words, and leaves exclude open", () => {
    expect(reasons("notAdded")).toEqual([
      null,
      SCENE_MONITOR_NEEDS_AN_ENTRY,
      SCENE_SEARCH_NEEDS_AN_ENTRY,
      null,
    ]);
    expect(labels("notAdded")).toEqual([
      SCENE_ADD,
      MONITOR_IN_WHISPARR,
      SCENE_SEARCH,
      SCENE_EXCLUDE,
    ]);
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
      SCENE_ADD,
      UNMONITOR_IN_WHISPARR,
      SCENE_SEARCH,
      SCENE_EXCLUDE,
    ]);
    expect(reasons("monitored")).toEqual([SCENE_IS_ALREADY_IN_WHISPARR, null, null, null]);
    expect(verbs("monitored")).toEqual(["add", "unmonitor", "search", "exclude"]);
  });
});

describe("a scene on the instance's exclusion list", () => {
  it("becomes the removing half, with the accent fill, and stops the other three", () => {
    expect(deriveSceneControls(input("excluded")).controls[3]).toEqual({
      key: "exclude",
      label: SCENE_REMOVE_EXCLUSION,
      variant: "primary",
      reason: null,
      verb: "removeExclusion",
    });
    expect(reasons("excluded")).toEqual([
      SCENE_IS_ON_THE_EXCLUSION_LIST,
      SCENE_IS_ON_THE_EXCLUSION_LIST,
      SCENE_IS_ON_THE_EXCLUSION_LIST,
      null,
    ]);
  });

  it("never shows both labels of the one exclusion control", () => {
    expect(labels("excluded")).not.toContain(SCENE_EXCLUDE);
    expect(labels("monitored")).not.toContain(SCENE_REMOVE_EXCLUSION);
  });
});

describe("a scene whose state was not established", () => {
  it("stops all four, each carrying a reason of its own, and fills none", () => {
    expect(reasons("statusUnknown")).toEqual([
      MONITORING_COULD_NOT_BE_READ,
      MONITORING_COULD_NOT_BE_READ,
      MONITORING_COULD_NOT_BE_READ,
      MONITORING_COULD_NOT_BE_READ,
    ]);
    expect(primaries("statusUnknown")).toEqual([]);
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

  it("puts a reason stopping one control on that control and draws no notice", () => {
    const controls = deriveSceneControls(
      input("notAdded", { actionRefusal: "instanceOffersNoRootFolder" }),
    );

    expect(reasons("notAdded", { actionRefusal: "instanceOffersNoRootFolder" })).toEqual([
      INSTANCE_OFFERS_NO_ROOT_FOLDER,
      SCENE_MONITOR_NEEDS_AN_ENTRY,
      SCENE_SEARCH_NEEDS_AN_ENTRY,
      null,
    ]);
    expect(controls.sharedReason).toBeNull();
    expect(controls.affectedControls).toBe(0);

    // The other setting reaches the same control under its own sentence.
    expect(reasons("notAdded", { actionRefusal: "instanceOffersNoQualityProfile" })).toEqual([
      INSTANCE_OFFERS_NO_QUALITY_PROFILE,
      SCENE_MONITOR_NEEDS_AN_ENTRY,
      SCENE_SEARCH_NEEDS_AN_ENTRY,
      null,
    ]);
  });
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
          (control) => control.variant === "primary" && control.label === SCENE_EXCLUDE,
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
      sentence: WHISPARR_STATUS_COULD_NOT_BE_READ,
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
      const stated =
        controls.sharedReason !== null ||
        controls.statusLine !== null ||
        controls.controls.some(
          (control) => control.key === "add" && control.reason !== SCENE_IS_ALREADY_IN_WHISPARR,
        );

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
      "a run with its own line",
      { run: { state: "completed", summary: "0 recorded by Whisparr, 0 refused." } },
      "0 recorded by Whisparr, 0 refused.",
      false,
    ],
    ["a run with no line", { run: { state: "completed", summary: null } }, RUN_FINISHED, false],
    ["a run that stopped", { run: { state: "stopped" } }, RUN_DID_NOT_FINISH, true],
  ])("states %s beneath it", (_named, over, sentence, failed) => {
    expect(deriveFileLink(linking(over)).statusLine).toEqual(
      sentence === null ? null : { sentence, failed },
    );
  });

  it("cannot be pressed again while its run is going", () => {
    expect(deriveFileLink(linking({ run: { state: "running" } })).reason).toBe(
      WAITING_FOR_WHISPARR,
    );
    expect(deriveFileLink(linking({ run: { state: "stopped" } })).reason).toBeNull();
  });
});
