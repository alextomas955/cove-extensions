import { describe, expect, it } from "vitest";

import {
  SYNC_IS_COUNTING,
  SYNC_IS_STARTING,
  SYNC_NOTHING_IDENTIFIED,
  SYNC_NOTHING_LEFT_TO_SYNC,
} from "../settingsCopy";
import {
  syncConfirmation,
  syncDisabledReason,
  type SyncControlState,
  type SyncCounts,
} from "./syncLibraryLogic";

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
  monitorAlso: false,
};

describe("the confirmation names the figures and the consequence", () => {
  // Transcribed by hand. One composed from the module's own clauses would always agree with it.
  it("names what it covers and what it skips, and that it monitors and downloads nothing", () => {
    expect(syncConfirmation(LIBRARY, false)).toBe(
      "Adds 5,894 new scenes to Whisparr and links your files to them and to the 4 already there, skipping 1,648 with no StashDB ID. Nothing is monitored or downloaded.",
    );
  });

  // The switch's helper states the upgrade, so the confirmation leaves it out.
  it("names what monitoring does", () => {
    expect(syncConfirmation(LIBRARY, true)).toBe(
      "Adds 5,894 new scenes to Whisparr and links your files to them and to the 4 already there, skipping 1,648 with no StashDB ID. Whisparr monitors each one.",
    );
  });

  it("reads as one scene at one, and drops the skip clause where nothing is skipped", () => {
    expect(syncConfirmation(ONE_SCENE, false)).toBe(
      "Adds 1 new scene to Whisparr and links your files to it. Nothing is monitored or downloaded.",
    );
  });

  it("names the source the skipped scenes have no ID from", () => {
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
      ),
    ).toBe(
      "Adds 4 new scenes to Whisparr and links your files to them, skipping 1 with no ThePornDB ID. Nothing is monitored or downloaded.",
    );
  });

  it("covers only the linking where everything is already in Whisparr", () => {
    expect(syncConfirmation(FULLY_HELD_WITH_FILES_OUTSTANDING, false)).toBe(
      "Links your files to the 5,898 scenes already in Whisparr, skipping 1,648 with no StashDB ID. Nothing is monitored or downloaded.",
    );
  });

  it("says it adds no scenes where nothing was counted", () => {
    expect(syncConfirmation(NOTHING, false)).toBe(
      "Adds no scenes to Whisparr. Nothing is monitored or downloaded.",
    );
  });
});

describe("the sync control states one reason at a time", () => {
  it("states a failed setup check over every other reason in force", () => {
    expect(
      syncDisabledReason({
        ...PRESSABLE,
        setupReason: "Whisparr Sync setup is not finished.",
        starting: true,
      }),
    ).toBe("Whisparr Sync setup is not finished.");
  });

  it("states the enqueue in flight over a count in flight", () => {
    expect(syncDisabledReason({ ...PRESSABLE, starting: true, counting: true })).toBe(
      SYNC_IS_STARTING,
    );
  });

  it("states a count in flight over there being nothing left", () => {
    expect(syncDisabledReason({ ...PRESSABLE, counting: true, counts: FULLY_HELD })).toBe(
      SYNC_IS_COUNTING,
    );
  });

  it("is pressable with counts held and nothing in flight", () => {
    expect(syncDisabledReason(PRESSABLE)).toBeNull();
  });

  // The run marks every scene the reader owns monitored, including ones the instance already
  // holds, so the same counts leave work to do with the choice on and none with it off.
  it("has nothing left to do on a fully held library with monitoring off", () => {
    expect(syncDisabledReason({ ...PRESSABLE, counts: FULLY_HELD, monitorAlso: false })).toBe(
      SYNC_NOTHING_LEFT_TO_SYNC,
    );
  });

  it("has work to do on the same library with monitoring on", () => {
    expect(syncDisabledReason({ ...PRESSABLE, counts: FULLY_HELD, monitorAlso: true })).toBeNull();
  });

  it("has nothing to do where the count identified no scene, with monitoring on or off", () => {
    expect(syncDisabledReason({ ...PRESSABLE, counts: NOTHING, monitorAlso: true })).toBe(
      SYNC_NOTHING_IDENTIFIED,
    );
    expect(syncDisabledReason({ ...PRESSABLE, counts: NOTHING, monitorAlso: false })).toBe(
      SYNC_NOTHING_IDENTIFIED,
    );
  });

  // A run registers and then hands the files over, and the second half is outstanding on its own
  // whenever a studio's catalogue arrived after its add. Reading the registering half alone left
  // the reader of a half-done library with nothing to press.
  it("has work to do where every entry is there and files are still to hand over", () => {
    expect(
      syncDisabledReason({
        ...PRESSABLE,
        counts: FULLY_HELD_WITH_FILES_OUTSTANDING,
        monitorAlso: false,
      }),
    ).toBeNull();
  });
});
