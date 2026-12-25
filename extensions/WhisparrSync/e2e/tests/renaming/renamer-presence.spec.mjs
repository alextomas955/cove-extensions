// What the Renamer beside Whisparr Sync does to Whisparr's own rename settings, one of which fails the
// setup check without it.
import { pollUntil } from "@cove-extensions/e2e/poll";

import { expect, SPEC_BUDGET_MS, switchRenamer, test } from "../../lib/connected-fixture.mjs";
import { SETUP_CHECK_ROUTE } from "../../lib/contract.mjs";
import { namingSettings } from "../../lib/reflect-owned-steps.mjs";
import { changeMediaManagement, mediaManagement } from "../../lib/whisparr-sync-fixtures.mjs";

// Two wakes of the shipped worker, with room for the write itself.
const TWO_WAKES_MS = 70_000;

test.describe.configure({ timeout: SPEC_BUDGET_MS });

// Whisparr replaces the whole naming row with what it is sent. Values other than its defaults show a
// member that was left out of the write.
test.use({
  stashdbStub: true,
  whisparrNaming: {
    renameMovies: true,
    renameScenes: true,
    standardSceneFormat: "{Studio CleanTitle} {Release-Date} {Scene CleanTitle} {[Quality Title]}",
    maxFilePathLength: 200,
  },
});

const renamingTurnedOff = (instance) =>
  pollUntil(
    () => namingSettings(instance),
    (naming) => !naming.renameMovies && !naming.renameScenes,
    { timeoutMs: TWO_WAKES_MS, intervalMs: 1_000, label: "Whisparr's renaming to be turned off" },
  );

/** Whether a fresh setup check is ready with Whisparr's Automatically Rename Folders as given. */
async function readyWithFolderRenaming(api, instance, on) {
  await changeMediaManagement(instance, { autoRenameFolders: on });
  return (await api.post(SETUP_CHECK_ROUTE, {})).json?.ready;
}

test.describe("a Renamer that is off", () => {
  test.use({ renamer: "disabled" });

  test("leaves Whisparr's renaming on, and turning it on turns every rename setting off and changes nothing else", async ({
    connected,
  }) => {
    const { api, instance, namingAtConnect } = connected;

    expect(await readyWithFolderRenaming(api, instance, true)).toBe(false);
    expect(await readyWithFolderRenaming(api, instance, false)).toBe(true);
    expect(await namingSettings(instance)).toEqual(namingAtConnect);
    const moving = await changeMediaManagement(instance, { autoRenameFolders: true });

    await switchRenamer(api, "enabled");

    expect(await renamingTurnedOff(instance)).toEqual({
      ...namingAtConnect,
      renameMovies: false,
      renameScenes: false,
    });
    await pollUntil(
      () => mediaManagement(instance),
      (settings) => !settings.autoRenameFolders,
      { timeoutMs: TWO_WAKES_MS, intervalMs: 1_000, label: "folder renaming to be turned off" },
    );
    expect(await mediaManagement(instance)).toEqual({ ...moving, autoRenameFolders: false });

    expect(await readyWithFolderRenaming(api, instance, true)).toBe(true);
    expect((await mediaManagement(instance)).autoRenameFolders).toBe(false);
  });
});

test.describe("a Renamer that is on", () => {
  // The fixture's own setup check would run before Whisparr's renaming has to be off.
  test.use({ renamer: "enabled", setupReady: false });

  test("turns Whisparr's renaming off when Whisparr is connected, and changes no other naming setting", async ({
    connected,
  }) => {
    const { instance, namingAtConnect } = connected;

    // Read once, because the worker would turn it off later without the save.
    expect(await namingSettings(instance)).toEqual({
      ...namingAtConnect,
      renameMovies: false,
      renameScenes: false,
    });
  });
});
