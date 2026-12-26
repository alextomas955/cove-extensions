import { describe, expect, it } from "vitest";

import { missingCard } from "../common/lib/testAnswers";
import type { Sent } from "../common/lib/testRoutes";
import { membersOf } from "../common/lib/totalTableLogic";
import {
  ACTION_DID_NOT_REACH_WHISPARR,
  INSTANCE_ANSWER_WAS_TOO_LARGE_TO_READ,
  INSTANCE_OFFERS_NO_QUALITY_PROFILE,
  INSTANCE_OFFERS_NO_ROOT_FOLDER,
  INSTANCE_REFUSED,
  MISSING_SCENE_IS_EXCLUDED,
  NO_AGREED_ROOT_FOR_THIS_ENTITY,
  SCENE_SEARCH_IS_WITH_WHISPARR,
  SCENE_SEARCH_NOT_CONFIRMED,
  SEARCH_WITH_NO_ENTRY,
} from "../common/ui/copy";
import type { MissingCard, MissingPerformerChip, SceneRefusalKind } from "../wire";
import {
  CARD_ACTION_AT_REST,
  cardActionLine,
  deriveCardRows,
  displayedState,
  overflowChipCount,
  visiblePerformerChips,
} from "./missingCardLogic";

function chip(id: string): MissingPerformerChip {
  return { providerPerformerId: id, name: `Performer ${id}` };
}

function scene(overrides: Partial<Sent<MissingCard>> = {}): Sent<MissingCard> {
  return missingCard({
    releaseDate: "2026-01-02",
    coverUrl: "https://provider.example/cover.jpg",
    studioName: "A studio",
    description: "A description",
    ...overrides,
  });
}

describe("a row the provider gave no value for is omitted", () => {
  it("omits the date and studio row when the scene names neither", () => {
    expect(deriveCardRows(scene({ releaseDate: null, studioName: null })).meta).toBeNull();
  });

  it("keeps the row when only one half is known", () => {
    expect(deriveCardRows(scene({ releaseDate: null })).meta).toEqual({
      releaseDate: null,
      studioName: "A studio",
    });
  });

  it("omits the description row when the scene carries none", () => {
    expect(deriveCardRows(scene({ description: null })).description).toBeNull();
  });

  it("omits a description that is present and blank", () => {
    expect(deriveCardRows(scene({ description: "   " })).description).toBeNull();
  });

  it("omits the chips row when the scene names no performer", () => {
    expect(deriveCardRows(scene({ performers: [] })).performers).toBeNull();
  });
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
  const EXPECTED: Record<SceneRefusalKind, { sentence: string; kind: string } | null> = {
    none: null,
    noInstanceConnected: null,
    callerMayNotReachThisScene: null,
    noIdentityInThisNamespace: null,
    severalIdentitiesInThisNamespace: null,
    didNotReachWhisparr: { sentence: ACTION_DID_NOT_REACH_WHISPARR, kind: "error" },
    instanceRefused: { sentence: INSTANCE_REFUSED, kind: "error" },
    answerTooLargeToRead: { sentence: INSTANCE_ANSWER_WAS_TOO_LARGE_TO_READ, kind: "error" },
    instanceOffersNoQualityProfile: {
      sentence: INSTANCE_OFFERS_NO_QUALITY_PROFILE,
      kind: "error",
    },
    instanceOffersNoRootFolder: { sentence: INSTANCE_OFFERS_NO_ROOT_FOLDER, kind: "error" },
    noAgreedRootForThisEntity: { sentence: NO_AGREED_ROOT_FOR_THIS_ENTITY, kind: "error" },
    noRootFolderInThisLibraryPath: {
      sentence:
        "Whisparr has no root folder for /archive/$&. Add one in Whisparr's Settings → Media Management.",
      kind: "error",
    },
    chosenQualityProfileGone: {
      sentence:
        "$& is no longer in Whisparr. Choose another quality profile in Settings → Extensions → Whisparr Sync.",
      kind: "error",
    },
    whisparrHasNoEntryForScene: { sentence: SEARCH_WITH_NO_ENTRY, kind: "muted" },
    whisparrAlreadyHoldsThisScene: null,
    whisparrIsNotMonitoringThisScene: null,
    sceneIsExcluded: { sentence: MISSING_SCENE_IS_EXCLUDED, kind: "error" },
    sceneIsNotExcluded: null,
    sceneIsAlreadyExcluded: null,
    sceneIsAlreadyInThatState: null,
  };

  // Both names hold a pattern that a replacement string would read as the text it replaces.
  it("reads every outcome as its sentence, with the profile or the path it names", () => {
    for (const refusal of membersOf(EXPECTED)) {
      expect(
        cardActionLine({
          ...CARD_ACTION_AT_REST,
          refusal,
          goneQualityProfile: "$&",
          libraryPath: "/archive/$&",
        }),
        refusal,
      ).toEqual(EXPECTED[refusal]);
    }
  });

  it("states nothing at rest", () => {
    expect(cardActionLine(CARD_ACTION_AT_REST)).toBeNull();
  });

  it("reads a request that produced no answer the same as one that reached nothing", () => {
    expect(cardActionLine({ ...CARD_ACTION_AT_REST, failed: true })).toEqual({
      sentence: ACTION_DID_NOT_REACH_WHISPARR,
      kind: "error",
    });
  });

  it("warns of a search Cove could not confirm", () => {
    expect(cardActionLine({ ...CARD_ACTION_AT_REST, search: "notConfirmed" })).toEqual({
      sentence: SCENE_SEARCH_NOT_CONFIRMED,
      kind: "warning",
    });
  });

  it("confirms a search Whisparr took, and a press that produced no answer outranks it", () => {
    const sent = { ...CARD_ACTION_AT_REST, search: "taken" as const };

    expect(cardActionLine(sent)).toEqual({
      sentence: SCENE_SEARCH_IS_WITH_WHISPARR,
      kind: "success",
    });
    expect(cardActionLine({ ...sent, failed: true })).toEqual({
      sentence: ACTION_DID_NOT_REACH_WHISPARR,
      kind: "error",
    });
  });
});

describe("a press that did not take leaves the card as it was", () => {
  it("draws the optimistic state only while the press is unsettled", () => {
    const pressed = {
      ...CARD_ACTION_AT_REST,
      inFlight: "monitor" as const,
      optimistic: "monitored" as const,
    };
    expect(displayedState("notAdded", pressed)).toBe("monitored");
  });

  it("returns to the pre-press state on a refusal, and stays there on a failure", () => {
    const before = "notAdded" as const;

    const refused = { ...CARD_ACTION_AT_REST, refusal: "instanceRefused" as const };
    expect(displayedState(before, refused)).toBe(before);

    const failed = { ...CARD_ACTION_AT_REST, failed: true };
    expect(displayedState(before, failed)).toBe(before);
  });

  it("draws what the instance answered once a press has taken", () => {
    expect(displayedState("monitored", CARD_ACTION_AT_REST)).toBe("monitored");
  });
});
