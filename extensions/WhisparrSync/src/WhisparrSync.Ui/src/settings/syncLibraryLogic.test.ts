import { describe, expect, it } from "vitest";

import { ACTION_REFRESH } from "../common/ui/copy";
import {
  SYNC_ALREADY_RUNNING,
  SYNC_COUNT,
  SYNC_DOWNLOADS_NOTHING,
  SYNC_IS_COUNTING,
  SYNC_IS_STARTING,
  SYNC_NEEDS_A_COUNT_FIRST,
  SYNC_NOTHING_LEFT_TO_SYNC,
} from "./settingsCopy";
import {
  countControl,
  monitorToggleReason,
  syncConfirmation,
  syncDisabledReason,
  type SyncControlState,
  type SyncCounts,
} from "./syncLibraryLogic";

describe("the count control's name and its one reason", () => {
  const IDLE = { counting: false, hasResult: false, syncRunning: false, connectionReason: null };
  // Copied from the page, which states it while the connection check fails.
  const CONNECTION_FAILED =
    "Whisparr Sync is not set up. This check failed: Whisparr connection. The Whisparr Sync settings say what to change.";

  // A failed count is not a reason to dim the control, or the reader has nothing to retry with.
  it("is named for a first press until a result exists, and has no reason when idle", () => {
    expect(countControl(IDLE)).toEqual({ name: SYNC_COUNT, reason: null });
    expect(countControl({ ...IDLE, hasResult: true })).toEqual({
      name: ACTION_REFRESH,
      reason: null,
    });
  });

  it("states one reason, the count in flight first, then a run, then the connection", () => {
    const everything = {
      ...IDLE,
      counting: true,
      syncRunning: true,
      connectionReason: CONNECTION_FAILED,
    };
    expect(countControl(everything).reason).toBe(SYNC_IS_COUNTING);
    expect(countControl({ ...everything, counting: false }).reason).toBe(SYNC_ALREADY_RUNNING);
    expect(countControl({ ...IDLE, connectionReason: CONNECTION_FAILED }).reason).toBe(
      CONNECTION_FAILED,
    );
  });
});

const LIBRARY: SyncCounts = {
  notYetThere: 5894,
  alreadyThere: 4,
  skipped: 1648,
  withNoFileRecorded: 0,
};
const ONE_SCENE: SyncCounts = {
  notYetThere: 1,
  alreadyThere: 0,
  skipped: 0,
  withNoFileRecorded: 0,
};
const NOTHING: SyncCounts = {
  notYetThere: 0,
  alreadyThere: 0,
  skipped: 0,
  withNoFileRecorded: 0,
};
const FULLY_HELD: SyncCounts = {
  notYetThere: 0,
  alreadyThere: 5898,
  skipped: 1648,
  withNoFileRecorded: 0,
};
const FULLY_HELD_WITH_FILES_OUTSTANDING: SyncCounts = { ...FULLY_HELD, withNoFileRecorded: 7 };

const PRESSABLE: SyncControlState = {
  setupReason: null,
  sharedReason: null,
  syncRunning: false,
  starting: false,
  counting: false,
  counts: LIBRARY,
  monitorAlso: false,
};

describe("the confirmation names the figures and the consequence", () => {
  // Transcribed by hand. One composed from the module's own clauses would always agree with it.
  it("names what it covers and what it skips, and that it monitors nothing", () => {
    expect(syncConfirmation(LIBRARY, false)).toBe(
      "Adds 5,894 new scenes to Whisparr and links your files to them and to the 4 already there, skipping 1,648 it can't identify. Nothing is monitored. Linking uses no extra disk space. It needs hard links on and renaming off in Whisparr. Adding a scene downloads nothing.",
    );
  });

  it("names what monitoring does, and what it does not do by itself", () => {
    expect(syncConfirmation(LIBRARY, true)).toBe(
      "Adds 5,894 new scenes to Whisparr and links your files to them and to the 4 already there, skipping 1,648 it can't identify. Each is marked monitored. Whisparr may then download a better copy of a monitored scene, if its quality profile allows upgrades. Linking uses no extra disk space. It needs hard links on and renaming off in Whisparr. Adding a scene downloads nothing.",
    );
  });

  it("reads as one scene at one, and drops the skip clause where nothing is skipped", () => {
    expect(syncConfirmation(ONE_SCENE, false)).toBe(
      "Adds 1 new scene to Whisparr and links your files to it. Nothing is monitored. Linking uses no extra disk space. It needs hard links on and renaming off in Whisparr. Adding a scene downloads nothing.",
    );
  });

  it("agrees with a single skipped scene", () => {
    expect(
      syncConfirmation(
        { notYetThere: 4, alreadyThere: 0, skipped: 1, withNoFileRecorded: 0 },
        false,
      ),
    ).toBe(
      "Adds 4 new scenes to Whisparr and links your files to them, skipping 1 it can't identify. Nothing is monitored. Linking uses no extra disk space. It needs hard links on and renaming off in Whisparr. Adding a scene downloads nothing.",
    );
  });

  // This clause has to hold at every size, so three assertions rather than one loop over sizes.
  it("says adding downloads nothing where nothing is offered", () => {
    expect(syncConfirmation(NOTHING, false)).toContain(SYNC_DOWNLOADS_NOTHING);
  });

  it("says adding downloads nothing at one scene", () => {
    expect(syncConfirmation(ONE_SCENE, true)).toContain(SYNC_DOWNLOADS_NOTHING);
  });

  it("says adding downloads nothing at library scale", () => {
    expect(syncConfirmation(LIBRARY, true)).toContain(SYNC_DOWNLOADS_NOTHING);
  });

  // Transcribed by hand, as the pins beside it are.
  it("names what is still to hand over ahead of what the run does", () => {
    expect(syncConfirmation(FULLY_HELD_WITH_FILES_OUTSTANDING, false)).toBe(
      "Links your files to the 5,898 scenes already in Whisparr, skipping 1,648 it can't identify. 7 of those have no file in Whisparr yet. Nothing is monitored. Linking uses no extra disk space. It needs hard links on and renaming off in Whisparr. Adding a scene downloads nothing.",
    );
  });

  it("reads as a singular sentence at one", () => {
    expect(syncConfirmation({ ...FULLY_HELD, withNoFileRecorded: 1 }, false)).toContain(
      "1 of those has no file in Whisparr yet.",
    );
  });

  it("leaves the clause out where the instance records a file for everything it holds", () => {
    expect(syncConfirmation(FULLY_HELD, false)).not.toContain("with no file recorded");
  });

  it("says it adds no scenes where nothing was counted", () => {
    expect(syncConfirmation(NOTHING, false)).toBe(
      "Adds no scenes to Whisparr. Nothing is monitored. Linking uses no extra disk space. It needs hard links on and renaming off in Whisparr. Adding a scene downloads nothing.",
    );
  });
});

describe("the sync control states one reason at a time", () => {
  it("states a failed setup check over every other reason in force", () => {
    expect(
      syncDisabledReason({
        ...PRESSABLE,
        setupReason: "Whisparr Sync is not set up.",
        sharedReason: "Cove could not read the stored connection.",
        syncRunning: true,
      }),
    ).toBe("Whisparr Sync is not set up.");
  });

  it("states the page's own reason over every other one in force", () => {
    expect(
      syncDisabledReason({
        ...PRESSABLE,
        sharedReason: "Cove could not read the stored connection.",
        syncRunning: true,
        starting: true,
        counts: null,
      }),
    ).toBe("Cove could not read the stored connection.");
  });

  it("states the run in flight over the enqueue in flight", () => {
    expect(syncDisabledReason({ ...PRESSABLE, syncRunning: true, starting: true })).toBe(
      SYNC_ALREADY_RUNNING,
    );
  });

  it("states the enqueue in flight over the absent count", () => {
    expect(syncDisabledReason({ ...PRESSABLE, starting: true, counts: null })).toBe(
      SYNC_IS_STARTING,
    );
  });

  it("states the absent count over there being nothing left", () => {
    expect(syncDisabledReason({ ...PRESSABLE, counts: null })).toBe(SYNC_NEEDS_A_COUNT_FIRST);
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

describe("the monitor choice states one reason at a time", () => {
  it("cannot be made while a run it would apply to is in flight", () => {
    expect(monitorToggleReason({ ...PRESSABLE, syncRunning: true })).toBe(SYNC_ALREADY_RUNNING);
    expect(monitorToggleReason({ ...PRESSABLE, syncRunning: true, starting: true })).toBe(
      SYNC_ALREADY_RUNNING,
    );
  });

  it("cannot be made while the enqueue that would read it is in flight", () => {
    expect(monitorToggleReason({ ...PRESSABLE, starting: true })).toBe(SYNC_IS_STARTING);
  });

  // Nothing else disables it: it issues no request and it is read at press time.
  it("can be made whatever else the page could not do", () => {
    expect(monitorToggleReason(PRESSABLE)).toBeNull();
    expect(
      monitorToggleReason({
        ...PRESSABLE,
        sharedReason: "Cove could not read the stored connection.",
        counts: null,
      }),
    ).toBeNull();
  });
});
