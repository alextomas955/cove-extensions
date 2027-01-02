import { describe, expect, it } from "vitest";

import { SYNC_IS_COUNTING, SYNC_IS_STARTING, syncCountFinishedSentence } from "./syncCopy";
import {
  onlyChecksDeletedFiles,
  syncConfirmation,
  syncDisabledReason,
  type SyncControlState,
  type SyncCounts,
} from "./syncLibrary";

const LIBRARY: SyncCounts = {
  notYetThere: 5894,
  alreadyThere: 4,
  skipped: 1648,
  withNoFileRecorded: 0,
  source: "stashDb",
};
const ONE_SCENE: SyncCounts = {
  notYetThere: 1,
  alreadyThere: 0,
  skipped: 0,
  withNoFileRecorded: 0,
  source: "stashDb",
};
const NOTHING: SyncCounts = {
  notYetThere: 0,
  alreadyThere: 0,
  skipped: 0,
  withNoFileRecorded: 0,
  source: "stashDb",
};
const FULLY_HELD: SyncCounts = {
  notYetThere: 0,
  alreadyThere: 5898,
  skipped: 1648,
  withNoFileRecorded: 0,
  source: "stashDb",
};
const FULLY_HELD_WITH_FILES_OUTSTANDING: SyncCounts = { ...FULLY_HELD, withNoFileRecorded: 7 };

const PRESSABLE: SyncControlState = {
  setupReason: null,
  starting: false,
  counting: false,
  counts: LIBRARY,
};

describe("the confirmation names the figures and the consequence", () => {
  it("says in paragraphs what it covers, and that it monitors and downloads nothing", () =>
    expect(syncConfirmation(LIBRARY, false, "unmonitor")).toBe(
      "Adds 5,894 new scenes to Whisparr and links your files to them and to the 4 already there.\n\nNothing is monitored or downloaded.\n\nA large library can take hours. You can keep using Cove.",
    ));

  it("names what monitoring does", () =>
    expect(syncConfirmation(LIBRARY, true, "unmonitor")).toBe(
      "Adds 5,894 new scenes to Whisparr and links your files to them and to the 4 already there.\n\nWhisparr monitors each scene once your file is linked. It may then download better files and delete the old ones, even if you added them yourself.\n\nA large library can take hours. You can keep using Cove.",
    ));

  it("reads as one scene at one", () =>
    expect(syncConfirmation(ONE_SCENE, false, "unmonitor")).toBe(
      "Adds 1 new scene to Whisparr and links your files to it.\n\nNothing is monitored or downloaded.\n\nA large library can take hours. You can keep using Cove.",
    ));

  it("covers only the linking where everything is already in Whisparr", () =>
    expect(syncConfirmation(FULLY_HELD_WITH_FILES_OUTSTANDING, false, "unmonitor")).toBe(
      "Links your files to the 5,898 scenes already in Whisparr.\n\nNothing is monitored or downloaded.\n\nA large library can take hours. You can keep using Cove.",
    ));

  it.each([
    [
      "unmonitor",
      "Cove checks for deleted or replaced files, and Whisparr stops monitoring the scenes whose files you deleted. Nothing is downloaded.",
    ],
    [
      "exclude",
      "Cove checks for deleted or replaced files, and Whisparr excludes the scenes whose files you deleted. Nothing is downloaded.",
    ],
    [
      "keepMonitored",
      "Cove checks for deleted or replaced files. The scenes whose files you deleted stay monitored, so Whisparr can download them again.",
    ],
  ] as const)(
    "names only the check for deleted or replaced files where that is all, with %s",
    (behavior, said) => expect(syncConfirmation(FULLY_HELD, false, behavior)).toBe(said),
  );
});

it("a count that ended says how many scenes in Whisparr have no file", () =>
  expect(
    syncCountFinishedSentence({
      notYetThere: 12,
      alreadyThere: 340,
      withNoFileRecorded: 20,
      skipped: 5,
      source: "stashDb",
    }),
  ).toBe(
    "Count finished: 12 not yet in Whisparr, 340 already in Whisparr (20 without a file), 5 skipped (no StashDB ID).",
  ));

describe("the sync control states one reason at a time", () => {
  it("states a failed setup check over every other reason in force", () =>
    expect(
      syncDisabledReason({
        ...PRESSABLE,
        setupReason: "Whisparr Sync setup is not finished.",
        starting: true,
      }),
    ).toBe("Whisparr Sync setup is not finished."));

  it("states the enqueue in flight over a count in flight", () =>
    expect(syncDisabledReason({ ...PRESSABLE, starting: true, counting: true })).toBe(
      SYNC_IS_STARTING,
    ));

  it("states a count in flight over there being nothing left", () =>
    expect(syncDisabledReason({ ...PRESSABLE, counting: true, counts: FULLY_HELD })).toBe(
      SYNC_IS_COUNTING,
    ));

  it("is pressable with counts held and nothing in flight", () =>
    expect(syncDisabledReason(PRESSABLE)).toBeNull());

  it.each([
    ["stashDb", "Cove found no video with a StashDB ID to sync."],
    ["thePornDb", "Cove found no video with a ThePornDB ID to sync."],
  ] as const)("has nothing to do where the count identified no scene of %s", (source, reason) =>
    expect(syncDisabledReason({ ...PRESSABLE, counts: { ...NOTHING, source } })).toBe(reason),
  );

  it("can be pressed on a fully held library, for the files that were deleted", () =>
    expect(syncDisabledReason({ ...PRESSABLE, counts: FULLY_HELD })).toBeNull());
});

describe("a run that only checks for deleted or replaced files", () => {
  it.each([
    ["is one on a fully held library", FULLY_HELD, false, true],
    // The count does not say which scenes are monitored.
    ["is not one with monitoring on", FULLY_HELD, true, false],
    ["is not one where a scene is not yet there", LIBRARY, false, false],
    [
      "is not one where files are still to hand over",
      FULLY_HELD_WITH_FILES_OUTSTANDING,
      false,
      false,
    ],
  ])("%s", (_, counts, monitorAlso, only) =>
    expect(onlyChecksDeletedFiles(counts, monitorAlso)).toBe(only),
  );
});
