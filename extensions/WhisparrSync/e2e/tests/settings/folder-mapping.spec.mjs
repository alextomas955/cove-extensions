// A file handed to an instance that mounts the library's volume at a path of its own. Cove sends a
// folder in the instance's spelling, which it works out from a stated path or from a library path
// that names the same directory as the instance's root. A path the instance cannot open links nothing
// and the run still completes, so the evidence is the instance's own file rows.
import { addCoveLibraryRoot } from "@cove-extensions/e2e/seed-media";
import { WHISPARR_DATA_MOUNT } from "@cove-extensions/e2e/whisparr";

import { WHISPARR_MONITORED } from "../../../src/WhisparrSync.Ui/src/common/ui/copy.ts";
import {
  FOLDER_AGREEMENT_CHANGE,
  FOLDER_AGREEMENT_SAVE,
  FOLDER_AGREEMENT_TITLE,
} from "../../../src/WhisparrSync.Ui/src/settings/settingsCopy.ts";
import { expect, setUpForSync, SPEC_BUDGET_MS, test } from "../../lib/connected-fixture.mjs";
import { SETTINGS_PAGE_PATH, SETUP_CHECK_ROUTE } from "../../lib/contract.mjs";
import { monitorStudio, pressReflectOwned } from "../../lib/reflect-owned-steps.mjs";
import { followJob, monitoredMenu, visit } from "../../lib/steps.mjs";
import { treeNameOf } from "../../lib/tree-steps.mjs";
import { ownedEntryHoldsFile, ownedFileRows } from "../../lib/whisparr-sync-fixtures.mjs";

/** The library root the seeded file sits under, and the directory the instance's root also names. */
const COVE_SHARED = "/shared";
const COVE_MEDIA_ROOT = `${COVE_SHARED}/media`;
const WHISPARR_MEDIA_ROOT = `${WHISPARR_DATA_MOUNT}/media`;

const COVE_ROOTS = ["/data", "/data2", COVE_SHARED];

const WRONG_MOUNT = "/nowhere/at/all";

// The instance attaches a file some time after the run that handed it over has finished.
const LINK_BUDGET_MS = 120_000;

test.describe.configure({ timeout: SPEC_BUDGET_MS });

test.use({ ownedMedia: true, instanceMount: WHISPARR_DATA_MOUNT, setupReady: false });

const promptFor = (page, root) => page.locator(`li[data-root="${root}"]`);

/**
 * Opens the settings page on one folder's prompt. A folder no check asks about is in a row of the
 * options card, which stays closed unless a folder in it needs a path.
 */
async function visitPrompt(page, baseUrl, prompt) {
  const row = page.getByRole("button", { name: new RegExp(`^${FOLDER_AGREEMENT_TITLE}`) });
  await visit(page, baseUrl, SETTINGS_PAGE_PATH, prompt.or(row).first(), "the settings page");
  if (!(await prompt.isVisible())) await row.click();
}

/** Saves `path` under one folder's prompt and answers with the outcome the server gave. */
async function statePath(page, prompt, path) {
  const field = prompt.getByRole("textbox");
  // A settled folder keeps its field closed until the reader opens it.
  const change = prompt.getByRole("button", { name: new RegExp(`^${FOLDER_AGREEMENT_CHANGE} `) });
  await expect(field.or(change)).toBeVisible();
  if (await change.isVisible()) await change.click();
  await field.fill(path);

  const answered = page.waitForResponse(
    (response) =>
      new URL(response.url()).pathname.endsWith("/addressing/folder-mappings") &&
      response.request().method() === "PUT",
  );
  await prompt.getByRole("button", { name: FOLDER_AGREEMENT_SAVE }).click();
  return (await (await answered).json()).outcome;
}

test("an instance mounting the volume elsewhere holds the file after a stated path, and after a library path that agrees with its root", async ({
  page,
  baseUrl,
  connected,
  isolatedCove,
}) => {
  const { api, instance, owned, run, studio, studioMonitored } = connected;

  const heldNames = async () =>
    (await ownedFileRows(instance, owned.entryId)).map((row) =>
      String(row.relativePath ?? row.path)
        .split("/")
        .pop(),
    );
  const linkFromTheMenu = async (marker) => {
    const treeName = await treeNameOf(isolatedCove.container, isolatedCove.sharedPath, marker);
    expect(await heldNames()).not.toContain(treeName);
    await followJob(api, (await pressReflectOwned(page)).jobId, "the reflect-owned run");
    await expect
      .poll(heldNames, {
        message: "the instance holds no file row for the file the library owns",
        timeout: LINK_BUDGET_MS,
      })
      .toContain(treeName);
  };

  await test.step("a root no library path agrees with fails the setup check", async () => {
    // The webhook is not registered yet, so the page is at that step and offers no Check again.
    expect((await api.post(SETUP_CHECK_ROUTE, {})).json.items).toContainEqual(
      expect.objectContaining({
        kind: "rootFolders",
        state: "failed",
        subject: WHISPARR_MEDIA_ROOT,
        reason: "rootNotInCoveLibrary",
        agreement: "nothingResolved",
      }),
    );
  });

  const prompt = promptFor(page, COVE_SHARED);

  await test.step("a stated path is stored only once the instance holds the folder under it", async () => {
    await visitPrompt(page, baseUrl, prompt);
    expect(await statePath(page, prompt, WRONG_MOUNT)).toBe("refused");
    expect(await statePath(page, prompt, WHISPARR_DATA_MOUNT)).toBe("stored");
  });

  await test.step("the instance holds the file under the stated path", async () => {
    await setUpForSync(api, isolatedCove);
    await monitorStudio(page, baseUrl, studio, studioMonitored);
    await linkFromTheMenu(run);

    // A file can be registered and attached to nothing.
    await expect
      .poll(() => ownedEntryHoldsFile(instance, owned.entryId), {
        message: "the instance's catalogue entry does not read as holding a file",
        timeout: LINK_BUDGET_MS,
      })
      .toBe(true);
    await expect(monitoredMenu(page), "the menu covers the control's own result").toBeHidden();
  });

  await test.step("blanking the field withdraws the stated path", async () => {
    await visitPrompt(page, baseUrl, prompt);
    expect(await statePath(page, prompt, "")).toBe("removed");
  });

  await test.step("the instance holds a second file once a library path agrees with its root", async () => {
    await owned.ownAnother();
    await addCoveLibraryRoot(api, COVE_MEDIA_ROOT, COVE_ROOTS);
    await setUpForSync(api, isolatedCove);

    const control = page.getByRole("button", { name: WHISPARR_MONITORED }).first();
    await visit(page, baseUrl, `/studio/${String(studio.id)}`, control, "the studio detail page");
    await control.click();
    await linkFromTheMenu(`${run} again`);
  });
});
