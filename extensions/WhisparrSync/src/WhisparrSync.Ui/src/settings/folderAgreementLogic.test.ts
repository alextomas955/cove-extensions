import { describe, expect, it } from "vitest";

import type {
  FolderAgreementRefusal,
  FolderAgreementRootLine,
  FolderAgreementView,
  FolderMappingSaveResult,
} from "../wire";
import {
  FOLDER_MORE_THAN_ONE_RESOLVED,
  FOLDER_NO_FILE_TO_PROBE_WITH,
  FOLDER_NOTHING_RESOLVED,
  FOLDER_PROBE_COULD_NOT_BE_READ,
  FOLDER_SAVE_DID_NOT_REACH,
  FOLDER_SAVE_NOT_A_LIBRARY_ROOT,
  FOLDER_SAVE_NOT_CONFIGURED,
  FOLDER_SAVE_REMOVED,
  FOLDER_SAVE_STORED,
} from "../common/ui/copy";
import {
  agreementLines,
  asksForAPath,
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
  return { root, refusal, pathsTried, mapping };
}

function settledLineFor(root: string, mapping: string): FolderAgreementRootLine {
  return { root, refusal: null, pathsTried: [], mapping };
}

function viewOf(...roots: FolderAgreementRootLine[]): FolderAgreementView {
  return { roots };
}

function answered(result: FolderMappingSaveResult): FolderSaveAnswer {
  return { kind: "answered", result };
}

describe("a page with every folder settled has nothing to show", () => {
  it("lists no folder for an answer with no folders", () => {
    expect(agreementLines(viewOf())).toEqual([]);
  });

  it("lists no folder before the read has answered at all", () => {
    expect(agreementLines(null)).toEqual([]);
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

  it("gives every refusal a sentence of its own", () => {
    const sentences = FOLDER_AGREEMENT_REFUSALS.map((refusal) =>
      reasonFor(lineFor("/media", refusal)),
    );

    for (const sentence of sentences) {
      expect(sentence?.length).toBeGreaterThan(0);
    }
    expect(new Set(sentences).size).toBe(FOLDER_AGREEMENT_REFUSALS.length);

    // An answer that could not be read is held apart from an answer of no.
    expect(reasonFor(lineFor("/media", "probeCouldNotBeRead"))).toBe(
      FOLDER_PROBE_COULD_NOT_BE_READ,
    );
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

  it("carries the refusal and the path tried where the path did not resolve", () => {
    const answer = answered({
      outcome: "refused",
      refusal: "nothingResolved",
      tried: ["/wrong/media/scene/clip.mp4"],
    });
    const sentence = saveAnswerSentence(answer);

    expect(sentence).toContain(FOLDER_NOTHING_RESOLVED);
    expect(sentence).toContain("/wrong/media/scene/clip.mp4");
    expect(saveSettled(answer)).toBe(false);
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
