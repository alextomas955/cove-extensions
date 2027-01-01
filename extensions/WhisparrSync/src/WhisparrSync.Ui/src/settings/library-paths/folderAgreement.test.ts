import { describe, expect, it, test } from "vitest";

import type {
  FolderAgreementRefusal,
  FolderAgreementRootLine,
  FolderMappingSaveResult,
} from "../../wire";
import { membersOf } from "../../common/lib/membersOf";
import { INSTANCE_OFFERS_NO_ROOT_FOLDER } from "../../common/ui/copy";
import { FOLDER_PROBE_COULD_NOT_BE_READ } from "../settingsCopy";
import {
  opensItsField,
  pathSaveRefusal,
  reasonFor,
  folderSaveOutcome,
  saveSettled,
  summaryOf,
  type FolderPress,
} from "./folderAgreement";
import {
  FOLDER_MORE_THAN_ONE_RESOLVED,
  FOLDER_NOTHING_RESOLVED,
  FOLDER_UNDER_NO_LIBRARY_ROOT,
  folderHasNoVideoOnDisk,
  folderNeedsAVideo,
} from "./libraryPathsCopy";

type FolderRefusal = NonNullable<FolderAgreementRefusal>;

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
  const STATED: Record<FolderRefusal, string> = {
    instanceDeclaresNoRoot: INSTANCE_OFFERS_NO_ROOT_FOLDER,
    noFileToProbeWith: folderNeedsAVideo(true),
    noFileOnDisk: folderHasNoVideoOnDisk(true),
    nothingResolved: FOLDER_NOTHING_RESOLVED,
    moreThanOneResolved: FOLDER_MORE_THAN_ONE_RESOLVED,
    probeCouldNotBeRead: FOLDER_PROBE_COULD_NOT_BE_READ,
    folderUnderNoLibraryRoot: FOLDER_UNDER_NO_LIBRARY_ROOT,
  };

  it.each(membersOf(STATED))("gives a sentence for %s", (refusal) =>
    expect(reasonFor(lineFor("/media", refusal), true)).toBe(STATED[refusal]),
  );

  it("names the stated path that Whisparr does not have the files at", () =>
    expect(reasonFor(lineFor("/films", "nothingResolved", ["/movies"], "/movies"), true)).toBe(
      "Whisparr does not have this folder's files at /movies. Check the path and save again. If Whisparr has only a folder inside it, add that folder as a library path in Cove and scan one video in it.",
    ));

  it("sends the reader to Check again only while the page has one", () => {
    const line = lineFor("/media", "noFileToProbeWith");

    expect(reasonFor(line, true)).toBe(
      "Add one video to this folder and scan the library. Then select Check again above.",
    );
    expect(reasonFor(line, false)).toBe("Add one video to this folder and scan the library.");
  });

  it("says nothing about a folder whose path works", () =>
    expect(reasonFor(settledLineFor("/media", "/data/media"), true)).toBeNull());
});

describe("a press opens the path field", () =>
  it("where a typed path can be checked and the field is not open already", () => {
    const states = [
      "needsPath",
      "needsScannedVideo",
      "found",
      "notFoundInWhisparr",
      "noScannedVideo",
      "notOnDisk",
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
      "notOnDisk",
      "notRead",
    ]);
  }));

describe("a path that cannot be saved", () => {
  const found = { ...settledLineFor("/media", "/data/media"), mapping: null };

  it("is an empty one", () => expect(pathSaveRefusal(found, "  ")).toBe("Enter a path first."));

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

  it("counts what needs something first, whatever the others are", () =>
    expect(says("needsPath", "found", "notRead", "needsScannedVideo", "needsPath")).toEqual({
      kind: "needs",
      paths: 2,
      videos: 1,
    }));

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
    { states: ["notOnDisk"], sentence: "Cove does not find its newest videos on disk" },
    {
      states: ["found", "notOnDisk", "notFoundInWhisparr"],
      sentence: "Cove does not find the newest videos of 1 of 3 library paths on disk.",
    },
  ] as const)("says of $states: $sentence", ({ states, sentence }) =>
    expect(says(...states)).toBe(sentence),
  );

  it("does not count a folder that is no longer a library path", () => {
    expect(says("found", "noLongerALibraryPath")).toBe("Found in Whisparr");
    expect(says("noLongerALibraryPath")).toBe(
      "Cove has no library path. Add one in Settings → Library → Paths & Storage.",
    );
  });
});

test.each<{ comes: string; press: FolderPress; mark: string; sentence: string; settled: boolean }>([
  {
    comes: "stored",
    press: answered({ outcome: "stored", refusal: null }),
    mark: "done",
    sentence: "Path saved. To use it for scenes already in Whisparr, run Library sync below.",
    settled: true,
  },
  {
    comes: "removed",
    press: answered({ outcome: "removed", refusal: null }),
    mark: "done",
    sentence: "Path removed.",
    settled: true,
  },
  {
    comes: "refused, with the typed path and not the files tried under it",
    press: answered({ outcome: "refused", refusal: "nothingResolved" }),
    mark: "problem",
    sentence:
      "Whisparr does not have this folder's files at /wrong/media. Check the path and save again. If Whisparr has only a folder inside it, add that folder as a library path in Cove and scan one video in it.",
    settled: false,
  },
  {
    comes: "refused for more than one path, without the paths",
    press: answered({ outcome: "refused", refusal: "moreThanOneResolved" }),
    mark: "problem",
    sentence: "Cove found this folder at more than one path in Whisparr. Enter the right one.",
    settled: false,
  },
  {
    comes: "a path that is none of Cove's folders",
    press: answered({ outcome: "notALibraryRoot", refusal: null }),
    mark: "problem",
    sentence: "That folder is not a Cove library path. Nothing was saved.",
    settled: false,
  },
  {
    comes: "no Whisparr to ask",
    press: answered({ outcome: "notConfigured", refusal: null }),
    mark: "problem",
    sentence: "Whisparr is not connected. Cove could not check the path.",
    settled: false,
  },
  {
    comes: "no answer",
    press: { kind: "unanswered", sent: SENT, notTaken: false },
    mark: "problem",
    sentence: "Cove could not finish the change. Try again.",
    settled: false,
  },
])("a save that came to $comes says so", ({ press, mark, sentence, settled }) => {
  expect(folderSaveOutcome(press, true)).toEqual({ mark, sentence });
  expect(saveSettled(press)).toBe(settled);
});
