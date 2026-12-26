import { describe, expect, it } from "vitest";

import type {
  FolderAgreementRefusal,
  FolderAgreementRootLine,
  FolderMappingSaveResult,
} from "../wire";
import {
  FOLDER_MORE_THAN_ONE_RESOLVED,
  FOLDER_SAVE_DID_NOT_REACH,
  FOLDER_SAVE_NOT_A_LIBRARY_ROOT,
  FOLDER_SAVE_NOT_CONFIGURED,
  FOLDER_SAVE_REMOVED,
  FOLDER_SAVE_STORED,
} from "./settingsCopy";
import {
  opensItsField,
  pathSaveRefusal,
  reasonFor,
  folderSaveOutcome,
  saveSettled,
  summaryOf,
  type FolderPress,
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

const SENT = { body: { coveRoot: "/media", instancePath: "/wrong/media" } };

function answered(answer: FolderMappingSaveResult): FolderPress {
  return { kind: "answered", sent: SENT, answer };
}

const inState = (state: FolderAgreementRootLine["state"], mapping: string | null = null) => ({
  ...lineFor("/media", "nothingResolved", [], mapping),
  state,
});

describe("each folder says why it needs something", () => {
  it("gives a sentence for every refusal", () => {
    const sentences = FOLDER_AGREEMENT_REFUSALS.map((refusal) =>
      reasonFor(lineFor("/media", refusal), true),
    );

    expect(new Set(sentences).size).toBe(FOLDER_AGREEMENT_REFUSALS.length);
    expect(sentences).not.toContain(null);
  });

  it("names the stated path that Whisparr does not have the files at", () => {
    expect(reasonFor(lineFor("/films", "nothingResolved", ["/movies"], "/movies"), true)).toBe(
      "Whisparr does not have this folder's files at /movies. Check the path and save again.",
    );
  });

  it("sends the reader to Check again only while the page has one", () => {
    const line = lineFor("/media", "noFileToProbeWith");

    expect(reasonFor(line, true)).toBe(
      "Add one video to this folder and scan the library. Then select Check again above.",
    );
    expect(reasonFor(line, false)).toBe("Add one video to this folder and scan the library.");
  });

  it("says nothing about a folder whose path works", () => {
    expect(reasonFor(settledLineFor("/media", "/data/media"), true)).toBeNull();
  });
});

describe("a press opens the path field", () => {
  it("where a typed path can be checked and the field is not open already", () => {
    const states = [
      "needsPath",
      "needsScannedVideo",
      "found",
      "notFoundInWhisparr",
      "noScannedVideo",
      "notRead",
      "noLongerALibraryPath",
    ] as const;

    expect(states.filter((state) => opensItsField(inState(state)))).toEqual([
      "found",
      "notFoundInWhisparr",
    ]);
    expect(states.filter((state) => opensItsField(inState(state, "/data")))).toEqual([
      "found",
      "notFoundInWhisparr",
      "notRead",
    ]);
  });
});

describe("a path that cannot be saved", () => {
  const found = { ...settledLineFor("/media", "/data/media"), mapping: null };

  it("is an empty one", () => {
    expect(pathSaveRefusal(found, "  ")).toBe("Enter a path first.");
  });

  it("is the one Cove uses already, whether it found it or was told it", () => {
    expect(pathSaveRefusal(found, "/data/media")).toBe("The path is not changed.");
    expect(pathSaveRefusal(settledLineFor("/media", "/data/media"), "/data/media ")).toBe(
      "The path is not changed.",
    );
    expect(pathSaveRefusal(found, "/data/other")).toBeNull();
  });

  it("is not the stated one that does not work, which can be tried again", () => {
    const line = lineFor("/media", "nothingResolved", ["/data/media"], "/data/media");

    expect(pathSaveRefusal(line, "/data/media")).toBeNull();
  });
});

describe("the closed row", () => {
  const says = (...states: FolderAgreementRootLine["state"][]) => {
    const summary = summaryOf(
      states.map((state) => inState(state)),
      true,
    );
    return summary.kind === "states" ? summary.sentence : summary;
  };

  it("counts what needs something first, whatever the others are", () => {
    expect(says("needsPath", "found", "notRead", "needsScannedVideo", "needsPath")).toEqual({
      kind: "needs",
      paths: 2,
      videos: 1,
    });
  });

  it("then says how many were not read, and where to try again", () => {
    expect(says("notRead", "found")).toBe(
      "Cove could not read 1 of 2 paths. Select Check again above.",
    );
    expect(summaryOf([inState("notRead"), inState("found")], false)).toEqual({
      kind: "states",
      sentence: "Cove could not read 1 of 2 paths.",
    });
  });

  it.each([
    { states: ["found"], sentence: "Found in Whisparr" },
    { states: ["found", "found"], sentence: "All found in Whisparr" },
    {
      states: ["found", "notFoundInWhisparr"],
      sentence: "1 of 2 found in Whisparr. The other needs no path.",
    },
    {
      states: ["found", "notFoundInWhisparr", "noScannedVideo"],
      sentence: "1 of 3 found in Whisparr. The others need no path.",
    },
    {
      states: ["notFoundInWhisparr", "noScannedVideo"],
      sentence: "None found in Whisparr. Finish the setup above.",
    },
  ] as const)("says of $states: $sentence", ({ states, sentence }) => {
    expect(says(...states)).toBe(sentence);
  });

  it("does not count a folder that is no longer a library path", () => {
    expect(says("found", "noLongerALibraryPath")).toBe("Found in Whisparr");
    expect(says("noLongerALibraryPath")).toBe(
      "Cove has no library path. Add one in Settings → Library → Paths & Storage.",
    );
  });
});

describe("what one save came to", () => {
  it("reads as settled where the path was stored", () => {
    const answer = answered({ outcome: "stored", refusal: null, tried: ["/data/media"] });

    expect(folderSaveOutcome(answer, true)).toEqual({
      kind: "success",
      sentence: FOLDER_SAVE_STORED,
    });
    expect(saveSettled(answer)).toBe(true);
  });

  it("reads as settled where a blank path removed the stored one", () => {
    const answer = answered({ outcome: "removed", refusal: null, tried: [] });

    expect(folderSaveOutcome(answer, true)).toEqual({
      kind: "success",
      sentence: FOLDER_SAVE_REMOVED,
    });
    expect(saveSettled(answer)).toBe(true);
  });

  it("names the path that was typed where Whisparr does not have the files there", () => {
    const answer = answered({
      outcome: "refused",
      refusal: "nothingResolved",
      tried: ["/wrong/media/scene/clip.mp4"],
    });

    expect(folderSaveOutcome(answer, true)).toEqual({
      kind: "error",
      sentence:
        "Whisparr does not have this folder's files at /wrong/media. Check the path and save again.",
    });
    expect(saveSettled(answer)).toBe(false);
  });

  it("states any other refusal alone, without repeating the paths tried", () => {
    const answer = answered({
      outcome: "refused",
      refusal: "moreThanOneResolved",
      tried: ["/a/scene/clip.mp4", "/b/scene/clip.mp4"],
    });

    expect(folderSaveOutcome(answer, true)).toEqual({
      kind: "error",
      sentence: FOLDER_MORE_THAN_ONE_RESOLVED,
    });
  });

  it("has its own sentence for a path that is none of Cove's folders", () => {
    const answer = answered({ outcome: "notALibraryRoot", refusal: null, tried: [] });

    expect(folderSaveOutcome(answer, true)).toEqual({
      kind: "error",
      sentence: FOLDER_SAVE_NOT_A_LIBRARY_ROOT,
    });
    expect(saveSettled(answer)).toBe(false);
  });

  it("has its own sentence where no instance was connected to ask", () => {
    const answer = answered({ outcome: "notConfigured", refusal: null, tried: [] });

    expect(folderSaveOutcome(answer, true)).toEqual({
      kind: "error",
      sentence: FOLDER_SAVE_NOT_CONFIGURED,
    });
    expect(saveSettled(answer)).toBe(false);
  });

  it("has its own sentence where the save never reached Cove", () => {
    const answer: FolderPress = { kind: "unanswered", sent: SENT };

    expect(folderSaveOutcome(answer, true)).toEqual({
      kind: "error",
      sentence: FOLDER_SAVE_DID_NOT_REACH,
    });
    expect(saveSettled(answer)).toBe(false);
  });
});
