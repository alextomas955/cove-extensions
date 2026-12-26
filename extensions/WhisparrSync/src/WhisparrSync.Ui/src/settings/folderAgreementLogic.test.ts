import { describe, expect, it } from "vitest";

import type {
  FolderAgreementRefusal,
  FolderAgreementRootLine,
  FolderMappingSaveResult,
} from "../wire";
import {
  FOLDER_MORE_THAN_ONE_RESOLVED,
  FOLDER_NO_FILE_TO_PROBE_WITH,
  FOLDER_NOTHING_RESOLVED,
  FOLDER_SAVE_DID_NOT_REACH,
  FOLDER_SAVE_NOT_A_LIBRARY_ROOT,
  FOLDER_SAVE_NOT_CONFIGURED,
  FOLDER_SAVE_REMOVED,
  FOLDER_SAVE_STORED,
} from "./settingsCopy";
import {
  asksForAPath,
  foldersWithARow,
  reasonFor,
  saveAnswerSentence,
  saveSettled,
  stateOf,
  withdrawsOnly,
  type FolderSaveAnswer,
} from "./folderAgreementLogic";

type FolderRefusal = NonNullable<FolderAgreementRefusal>;

// Transcribed by hand from the C# enum. A list derived from the module under test would always agree.
const FOLDER_AGREEMENT_REFUSALS: readonly FolderRefusal[] = [
  "instanceDeclaresNoRoot",
  "noFileToProbeWith",
  "nothingResolved",
  "moreThanOneResolved",
  "probeCouldNotBeRead",
  "folderUnderNoLibraryRoot",
];

function lineFor(
  root: string,
  refusal: FolderAgreementRefusal,
  pathsTried: string[] = [],
  mapping: string | null = null,
): FolderAgreementRootLine {
  return { root, state: "needsPath", instancePath: null, refusal, pathsTried, mapping };
}

function settledLineFor(root: string, mapping: string): FolderAgreementRootLine {
  return { root, state: "found", instancePath: mapping, refusal: null, pathsTried: [], mapping };
}

function answered(result: FolderMappingSaveResult): FolderSaveAnswer {
  return { kind: "answered", result };
}

describe("which folders have a row", () => {
  const unstated = (state: FolderAgreementRootLine["state"]) => ({
    ...lineFor("/media", "nothingResolved"),
    state,
  });

  it("leaves out a folder with no stated path that nothing needs", () => {
    expect(
      foldersWithARow([
        unstated("found"),
        unstated("notFoundInWhisparr"),
        unstated("noScannedVideo"),
        unstated("notRead"),
      ]),
    ).toEqual([]);
  });

  it("has one for a folder that needs something, and for every stated path", () => {
    const lines = [
      unstated("needsPath"),
      unstated("needsScannedVideo"),
      settledLineFor("/archive", "/data/archive"),
      { ...settledLineFor("/old", "/data/old"), state: "noLongerALibraryPath" as const },
    ];

    expect(foldersWithARow(lines)).toEqual(lines);
  });

  it("shows a stated path alone while Whisparr could not be asked about it", () => {
    const rows = foldersWithARow([
      { ...lineFor("/media", "probeCouldNotBeRead", [], "/data/media"), state: "notRead" },
    ]);

    expect(rows.map(stateOf)).toEqual(["settled"]);
  });
});

describe("each folder says what happened to it", () => {
  it("gives the reason where nothing resolved", () => {
    expect(reasonFor(lineFor("/media", "nothingResolved", ["/data/media/scene/clip.mp4"]))).toBe(
      FOLDER_NOTHING_RESOLVED,
    );
    expect(stateOf(lineFor("/media", "nothingResolved"))).toBe("needsAPath");
  });

  it("says the places cannot be told apart, and that a stated path settles it", () => {
    expect(reasonFor(lineFor("/media", "moreThanOneResolved", ["/data/media", "/mnt/media"]))).toBe(
      FOLDER_MORE_THAN_ONE_RESOLVED,
    );
    expect(stateOf(lineFor("/media", "moreThanOneResolved"))).toBe("needsAPath");
  });

  it("states a folder with no file to ask about, and asks for nothing", () => {
    expect(reasonFor(lineFor("/media", "noFileToProbeWith"))).toBe(FOLDER_NO_FILE_TO_PROBE_WITH);
    expect(stateOf(lineFor("/media", "noFileToProbeWith"))).toBe("nothingToSettle");
    expect(asksForAPath(lineFor("/media", "noFileToProbeWith"))).toBe(false);
  });

  it("asks for a path for every refusal a stated one could settle", () => {
    const asking = FOLDER_AGREEMENT_REFUSALS.filter((refusal) =>
      asksForAPath(lineFor("/media", refusal)),
    );

    expect([...asking].sort()).toEqual(
      [
        "folderUnderNoLibraryRoot",
        "instanceDeclaresNoRoot",
        "moreThanOneResolved",
        "nothingResolved",
        "probeCouldNotBeRead",
      ].sort(),
    );
  });
});

describe("a folder whose stated path is working", () => {
  it("reads as settled, with nothing left to say about it", () => {
    expect(stateOf(settledLineFor("/media", "/data/media"))).toBe("settled");
    expect(reasonFor(settledLineFor("/media", "/data/media"))).toBeNull();
  });

  it("asks for a path, so the stated one can be withdrawn", () => {
    expect(asksForAPath(settledLineFor("/media", "/data/media"))).toBe(true);
    expect(withdrawsOnly(settledLineFor("/media", "/data/media"))).toBe(false);
  });
});

describe("a folder carrying a stated path and a reason at once", () => {
  it("offers only the withdrawal where no path typed could be stored", () => {
    const line = lineFor("/media", "noFileToProbeWith", [], "/data/media");

    expect(withdrawsOnly(line)).toBe(true);
    expect(asksForAPath(line)).toBe(false);
  });

  it("asks for a path where a typed one could settle the reason", () => {
    const line = lineFor("/media", "nothingResolved", ["/data/media"], "/mnt/media");

    expect(withdrawsOnly(line)).toBe(false);
    expect(asksForAPath(line)).toBe(true);
  });

  it("offers neither where that reason carries no stated path", () => {
    const line = lineFor("/media", "noFileToProbeWith");

    expect(asksForAPath(line)).toBe(false);
    expect(withdrawsOnly(line)).toBe(false);
  });
});

describe("what one save came to", () => {
  it("reads as settled where the path was stored", () => {
    const answer = answered({ outcome: "stored", refusal: null, tried: ["/data/media"] });

    expect(saveAnswerSentence(answer)).toBe(FOLDER_SAVE_STORED);
    expect(saveSettled(answer)).toBe(true);
  });

  it("reads as settled where a blank path removed the stored one", () => {
    const answer = answered({ outcome: "removed", refusal: null, tried: [] });

    expect(saveAnswerSentence(answer)).toBe(FOLDER_SAVE_REMOVED);
    expect(saveSettled(answer)).toBe(true);
  });

  it("names the path tried where the path did not resolve, in one sentence about it", () => {
    const answer = answered({
      outcome: "refused",
      refusal: "nothingResolved",
      tried: ["/wrong/media/scene/clip.mp4"],
    });

    expect(saveAnswerSentence(answer)).toBe(
      "Whisparr has no file of the right size under /wrong/media/scene/clip.mp4. Check the path and save again.",
    );
    expect(saveSettled(answer)).toBe(false);
  });

  it("states any other refusal alone, without repeating the paths tried", () => {
    const answer = answered({
      outcome: "refused",
      refusal: "moreThanOneResolved",
      tried: ["/a/scene/clip.mp4", "/b/scene/clip.mp4"],
    });

    expect(saveAnswerSentence(answer)).toBe(FOLDER_MORE_THAN_ONE_RESOLVED);
  });

  it("has its own sentence for a path that is none of Cove's folders", () => {
    const answer = answered({ outcome: "notALibraryRoot", refusal: null, tried: [] });

    expect(saveAnswerSentence(answer)).toBe(FOLDER_SAVE_NOT_A_LIBRARY_ROOT);
    expect(saveSettled(answer)).toBe(false);
  });

  it("has its own sentence where no instance was connected to ask", () => {
    const answer = answered({ outcome: "notConfigured", refusal: null, tried: [] });

    expect(saveAnswerSentence(answer)).toBe(FOLDER_SAVE_NOT_CONFIGURED);
    expect(saveSettled(answer)).toBe(false);
  });

  it("has its own sentence where the save never reached Cove", () => {
    const answer: FolderSaveAnswer = { kind: "didNotReach" };

    expect(saveAnswerSentence(answer)).toBe(FOLDER_SAVE_DID_NOT_REACH);
    expect(saveSettled(answer)).toBe(false);
  });
});
