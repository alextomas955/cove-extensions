import { describe, expect, it } from "vitest";

import { missingActionResult, missingCard, refusal } from "../common/lib/testAnswers";
import { membersOf } from "../common/lib/membersOf";
import {
  CHANGE_DID_NOT_FINISH,
  INSTANCE_ANSWER_WAS_TOO_LARGE_TO_READ,
  INSTANCE_DID_NOT_REPORT_THE_CHANGE,
  INSTANCE_HOLDS_NO_SUCH_ENTRY,
  INSTANCE_OFFERS_NO_QUALITY_PROFILE,
  INSTANCE_OFFERS_NO_ROOT_FOLDER,
  INSTANCE_REFUSED,
  METADATA_SOURCE_NOT_READ,
  NO_AGREED_ROOT_FOR_THIS_ENTITY,
  START_DATE_HAS_NO_TAG,
  VIDEO_IS_A_MOVIE,
  SCENE_SEARCH_IS_WITH_WHISPARR,
  SCENE_SEARCH_NOT_CONFIRMED,
  WHISPARR_REFUSED_THE_READ,
} from "../common/ui/copy";
import { MISSING_SCENE_IS_EXCLUDED, SEARCH_WITH_NO_ENTRY } from "./missingCopy";
import type {
  MissingBulkVerb,
  MissingCard,
  MissingPerformerChip,
  MissingSceneActionResult,
  RefusalKind,
  WhisparrEntityState,
} from "../wire";
import {
  cardPressLine,
  deriveCardRows,
  displayedState,
  monitorToggleVerb,
  overflowChipCount,
  visiblePerformerChips,
  type CardPress,
} from "./cardContent";

function chip(id: string): MissingPerformerChip {
  return { providerPerformerId: id, name: `Performer ${id}` };
}

function scene(overrides: Partial<MissingCard> = {}): MissingCard {
  return missingCard({
    releaseDate: "2026-01-02",
    coverUrl: "https://provider.example/cover.jpg",
    studioName: "A studio",
    description: "A description",
    ...overrides,
  });
}

function answered(
  sent: MissingBulkVerb,
  over: Partial<MissingSceneActionResult> = {},
  readSince = false,
): CardPress {
  return { press: { kind: "answered", sent, answer: missingActionResult(over) }, readSince };
}

const inFlight = (sent: MissingBulkVerb): CardPress => ({
  press: { kind: "inFlight", sent },
  readSince: false,
});

const UNANSWERED: CardPress = {
  press: { kind: "unanswered", sent: "monitor", notTaken: false },
  readSince: false,
};

describe("a row the provider gave no value for is omitted", () => {
  it("omits the date and studio row when the scene names neither", () =>
    expect(deriveCardRows(scene({ releaseDate: null, studioName: null })).meta).toBeNull());

  it("keeps the row when only one half is known", () =>
    expect(deriveCardRows(scene({ releaseDate: null })).meta).toEqual({
      releaseDate: null,
      notReleasedYet: false,
      studioName: "A studio",
    }));

  it("omits the description row when the scene carries none", () =>
    expect(deriveCardRows(scene({ description: null })).description).toBeNull());

  it("omits a description that is present and blank", () =>
    expect(deriveCardRows(scene({ description: "   " })).description).toBeNull());

  it("omits the chips row when the scene names no performer", () =>
    expect(deriveCardRows(scene({ performers: [] })).performers).toBeNull());
});

describe("performer chips are capped and the rest become a count", () => {
  it("draws at most four", () => {
    const performers = ["a", "b", "c", "d", "e", "f"].map(chip);
    expect(visiblePerformerChips(performers)).toHaveLength(4);
    expect(visiblePerformerChips(performers).map((one) => one.providerPerformerId)).toEqual([
      "a",
      "b",
      "c",
      "d",
    ]);
  });

  it("counts the remainder, and counts nothing at or below the cap", () => {
    expect(overflowChipCount(["a", "b", "c", "d", "e", "f"].map(chip))).toBe(2);
    expect(overflowChipCount(["a", "b", "c", "d"].map(chip))).toBe(0);
    expect(overflowChipCount([])).toBe(0);
  });
});

describe("what is stated beneath the action row", () => {
  const EXPECTED: Record<RefusalKind, { sentence: string; mark: string } | null> = {
    none: null,
    notConfigured: {
      sentence: "Whisparr is not connected. Connect it in Settings → Extensions → Whisparr Sync.",
      mark: "problem",
    },
    callerMayNotReachThisEntity: {
      sentence: "Your Cove account does not have access to this scene. Nothing was changed.",
      mark: "problem",
    },
    noIdentityInThisNamespace: { sentence: CHANGE_DID_NOT_FINISH, mark: "problem" },
    severalIdentitiesInThisNamespace: { sentence: CHANGE_DID_NOT_FINISH, mark: "problem" },
    didNotReachWhisparr: { sentence: CHANGE_DID_NOT_FINISH, mark: "problem" },
    instanceRefused: { sentence: INSTANCE_REFUSED, mark: "problem" },
    answerTooLargeToRead: { sentence: INSTANCE_ANSWER_WAS_TOO_LARGE_TO_READ, mark: "problem" },
    noQualityProfile: {
      sentence: INSTANCE_OFFERS_NO_QUALITY_PROFILE,
      mark: "problem",
    },
    noRootFolder: { sentence: INSTANCE_OFFERS_NO_ROOT_FOLDER, mark: "problem" },
    noAgreedRootForThisEntity: { sentence: NO_AGREED_ROOT_FOR_THIS_ENTITY, mark: "problem" },
    noRootFolderInThisLibraryPath: {
      sentence:
        "Whisparr has no root folder for /archive/$&. Add one in Whisparr's Settings → Media Management.",
      mark: "problem",
    },
    chosenQualityProfileGone: {
      sentence:
        "$& is no longer in Whisparr. Choose another quality profile in Settings → Extensions → Whisparr Sync.",
      mark: "problem",
    },
    instanceDidNotReportTheChange: {
      sentence: INSTANCE_DID_NOT_REPORT_THE_CHANGE,
      mark: "problem",
    },
    // No card is answered these four, which are about a studio, a performer or a video.
    metadataSourceNotRead: { sentence: METADATA_SOURCE_NOT_READ, mark: "problem" },
    instanceHoldsNoSuchEntity: { sentence: INSTANCE_HOLDS_NO_SUCH_ENTRY, mark: "problem" },
    startDateHasNoTag: { sentence: START_DATE_HAS_NO_TAG, mark: "problem" },
    videoIsMovie: { sentence: VIDEO_IS_A_MOVIE, mark: "problem" },
    whisparrHasNoEntryForScene: { sentence: SEARCH_WITH_NO_ENTRY, mark: "info" },
    whisparrAlreadyHoldsThisScene: null,
    whisparrIsNotMonitoringThisScene: null,
    sceneIsExcluded: { sentence: MISSING_SCENE_IS_EXCLUDED, mark: "problem" },
    sceneIsNotExcluded: null,
    sceneIsAlreadyExcluded: null,
    sceneIsAlreadyInThatState: null,
    // Only the job of a selection is answered these.
    whisparrHasNoFileForScene: null,
    fileIsAtTheWantedQuality: null,
    qualityProfileAllowsNoUpgrades: null,
    downloadsPaused: {
      sentence:
        "Nothing was searched, because downloads are paused. Resume them in Settings → Extensions → Whisparr Sync.",
      mark: "problem",
    },
    libraryMayHaveScene: {
      sentence:
        "You may already have this scene. A video in your library has the same file fingerprint, but no StashDB ID.",
      mark: "problem",
    },
  };

  // Both names hold a pattern that a replacement string would treat as special.
  it("reads every outcome as its sentence, with the profile or the path it names", () => {
    for (const kind of membersOf(EXPECTED)) {
      expect(
        cardPressLine(
          answered("monitor", {
            refusal: refusal(kind, { goneQualityProfile: "$&", libraryPath: "/archive/$&" }),
          }),
          missingCard({ state: "notAdded" }),
          "StashDB",
          true,
        ),
        kind,
      ).toEqual(EXPECTED[kind]);
    }
  });

  // Whisparr can have unmonitored the scene before it refused to exclude it.
  it("does not say that nothing was changed for an Exclude Whisparr refused", () =>
    expect(
      cardPressLine(
        answered("exclude", { refusal: refusal("instanceRefused") }),
        missingCard({ state: "monitored" }),
        "StashDB",
        true,
      ),
    ).toEqual({ sentence: WHISPARR_REFUSED_THE_READ, mark: "problem" }));

  it.each<[string, CardPress | undefined, ReturnType<typeof cardPressLine>]>([
    ["nothing with no press on record", undefined, null],
    ["nothing while a press waits", inFlight("search"), null],
    [
      "that a press with no answer did not finish",
      UNANSWERED,
      { sentence: CHANGE_DID_NOT_FINISH, mark: "problem" },
    ],
    [
      "a search Whisparr took, also once the page was read again",
      answered("search", { searchIsWithWhisparr: true }, true),
      { sentence: SCENE_SEARCH_IS_WITH_WHISPARR, mark: "done" },
    ],
    [
      "a problem with a search Cove could not confirm",
      answered("search"),
      { sentence: SCENE_SEARCH_NOT_CONFIRMED, mark: "problem" },
    ],
  ])("states %s", (_, press, line) =>
    expect(cardPressLine(press, missingCard(), "StashDB", true)).toEqual(line),
  );

  // The scene can be monitored in Whisparr itself, or from another page, after Cove stopped a press.
  it("says no more of a stopped Monitor once the scene is monitored", () => {
    const stopped = answered("monitor", { refusal: refusal("libraryMayHaveScene") }, true);

    expect(
      cardPressLine(stopped, missingCard({ state: "unmonitored" }), "StashDB", true),
    ).not.toBeNull();
    expect(cardPressLine(stopped, missingCard({ state: "monitored" }), "StashDB", true)).toBeNull();
  });
});

describe("the state the card draws, and which way its monitor control acts", () =>
  it.each<[string, WhisparrEntityState, CardPress | undefined, WhisparrEntityState, string]>([
    ["with no press, the page's", "monitored", undefined, "monitored", "unmonitor"],
    ["while Monitor waits, the page's", "notAdded", inFlight("monitor"), "notAdded", "monitor"],
    [
      "while Unmonitor waits, the page's",
      "monitored",
      inFlight("unmonitor"),
      "monitored",
      "unmonitor",
    ],
    ["while Exclude waits, the page's", "monitored", inFlight("exclude"), "monitored", "unmonitor"],
    ["while Search waits, the page's", "monitored", inFlight("search"), "monitored", "unmonitor"],
    ["with no answer, the page's", "notAdded", UNANSWERED, "notAdded", "monitor"],
    [
      "after a refusal, the page's",
      "notAdded",
      answered("monitor", { refusal: refusal("instanceRefused") }),
      "notAdded",
      "monitor",
    ],
    [
      "after an answer, the one it names",
      "monitored",
      answered("unmonitor", { state: "unmonitored" }),
      "unmonitored",
      "monitor",
    ],
    [
      "after a search that found no entry, the one it names",
      "monitored",
      answered("search", { refusal: refusal("whisparrHasNoEntryForScene"), state: "notAdded" }),
      "notAdded",
      "monitor",
    ],
    [
      "once the page was read again, the page's",
      "unmonitored",
      answered("monitor", {}, true),
      "unmonitored",
      "monitor",
    ],
  ])("%s", (_, onPage, press, drawn, verb) => {
    const state = displayedState(onPage, press);
    expect(state).toBe(drawn);
    expect(monitorToggleVerb(state, press)).toBe(verb);
  }));
