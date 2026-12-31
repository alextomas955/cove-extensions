import { describe, expect, it } from "vitest";

import { SYNC_IS_COUNTING, SYNC_IS_STARTING, SYNC_NOTHING_IDENTIFIED } from "./syncCopy";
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
  it("names what it covers and what it skips, and that it monitors and downloads nothing", () =>
    expect(syncConfirmation(LIBRARY, false, "unmonitor")).toBe(
      "Adds 5,894 new scenes to Whisparr and links your files to them and to the 4 already there, skipping 1,648 with no StashDB ID. Nothing is monitored or downloaded. A large library can take hours, but you can keep using Cove, and starting the sync again does not add a scene twice.",
    ));

  it("names what monitoring does", () =>
    expect(syncConfirmation(LIBRARY, true, "unmonitor")).toBe(
      "Adds 5,894 new scenes to Whisparr and links your files to them and to the 4 already there, skipping 1,648 with no StashDB ID. Whisparr monitors each one, except scenes whose file it does not get. A later sync can monitor those. A large library can take hours, but you can keep using Cove, and starting the sync again does not add a scene twice.",
    ));

  it("reads as one scene at one, and drops the skip clause where nothing is skipped", () =>
    expect(syncConfirmation(ONE_SCENE, false, "unmonitor")).toBe(
      "Adds 1 new scene to Whisparr and links your files to it. Nothing is monitored or downloaded. A large library can take hours, but you can keep using Cove, and starting the sync again does not add a scene twice.",
    ));

  it("names the source the skipped scenes have no ID from", () =>
    expect(
      syncConfirmation(
        {
          notYetThere: 4,
          alreadyThere: 0,
          skipped: 1,
          withNoFileRecorded: 0,
          source: "thePornDb",
        },
        false,
        "unmonitor",
      ),
    ).toBe(
      "Adds 4 new scenes to Whisparr and links your files to them, skipping 1 with no ThePornDB ID. Nothing is monitored or downloaded. A large library can take hours, but you can keep using Cove, and starting the sync again does not add a scene twice.",
    ));

  it("covers only the linking where everything is already in Whisparr", () =>
    expect(syncConfirmation(FULLY_HELD_WITH_FILES_OUTSTANDING, false, "unmonitor")).toBe(
      "Links your files to the 5,898 scenes already in Whisparr, skipping 1,648 with no StashDB ID. Nothing is monitored or downloaded. A large library can take hours, but you can keep using Cove, and starting the sync again does not add a scene twice.",
    ));

  it.each([
    [
      "unmonitor",
      "Nothing is left to add. Cove checks for deleted or replaced files, and Whisparr stops monitoring the scenes whose files you deleted. Nothing is downloaded.",
    ],
    [
      "exclude",
      "Nothing is left to add. Cove checks for deleted or replaced files, and Whisparr excludes the scenes whose files you deleted. Nothing is downloaded.",
    ],
    [
      "keepMonitored",
      "Nothing is left to add. Cove checks for deleted or replaced files. The scenes whose files you deleted stay monitored, so Whisparr can download them again.",
    ],
  ] as const)(
    "names only the check for deleted or replaced files where that is all, with %s",
    (behavior, said) => expect(syncConfirmation(FULLY_HELD, false, behavior)).toBe(said),
  );
});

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

  it("has nothing to do where the count identified no scene", () =>
    expect(syncDisabledReason({ ...PRESSABLE, counts: NOTHING })).toBe(SYNC_NOTHING_IDENTIFIED));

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
