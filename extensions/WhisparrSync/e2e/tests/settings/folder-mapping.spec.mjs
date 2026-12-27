// A file handed to an instance that mounts the library's volume at a path of its own. Cove sends a
// folder in the instance's spelling, which it works out from a stated path or from a library path
// that names the same directory as the instance's root. A path the instance cannot open links nothing
// and the run still completes, so the evidence is the instance's own file rows.
import { expect } from "@cove-extensions/e2e";
import { visit } from "@cove-extensions/e2e/visit";

import { LIBRARY_PATHS_CARD } from "../../../src/WhisparrSync.Ui/src/common/ui/copy.ts";
import {
  ACTION_LINK_MY_FILES,
  WHISPARR_MONITORED,
} from "../../../src/WhisparrSync.Ui/src/monitoring/monitoringCopy.ts";
import {
  FOLDER_AGREEMENT_SAVE,
  FOLDER_AGREEMENT_WITHDRAW,
  LIBRARY_PATHS_SHOW,
} from "../../../src/WhisparrSync.Ui/src/settings/library-paths/libraryPathsCopy.ts";
import { ROW_CHANGE } from "../../../src/WhisparrSync.Ui/src/settings/settingsCopy.ts";
import { setUpForSync, SPEC_BUDGET_MS, test } from "../../lib/connected-fixture.mjs";
import {
  COVE_ROOTS,
  COVE_SHARED,
  SETTINGS_PAGE_PATH,
  SETUP_CHECK_ROUTE,
} from "../../lib/contract.mjs";
import { addCoveLibraryRoot } from "../../lib/cove-library-roots.mjs";
import { followJob } from "../../lib/job-steps.mjs";
import { monitoredMenu, monitorStudio } from "../../lib/page-steps.mjs";
import { treeNameOf } from "../../lib/tree-steps.mjs";
import { WHISPARR_DATA_MOUNT } from "../../lib/whisparr-fixture.mjs";
import { ownedEntryHoldsFile, ownedFileRows } from "../../lib/whisparr-instance.mjs";

/** The one directory the instance's root names, as each product spells it. */
const COVE_MEDIA_ROOT = `${COVE_SHARED}/media`;
const WHISPARR_MEDIA_ROOT = `${WHISPARR_DATA_MOUNT}/media`;

const WRONG_MOUNT = "/nowhere/at/all";

const GESTURE_BUDGET_MS = 60_000;

// The instance attaches a file some time after the run that handed it over has finished.
const LINK_BUDGET_MS = 120_000;

test.describe.configure({ timeout: SPEC_BUDGET_MS });

test.use({ ownedMedia: true, instanceMount: WHISPARR_DATA_MOUNT, setupReady: false });

/** Presses the link-files row and answers what the browser itself received. */
async function pressLinkFiles(page) {
  const answered = page.waitForResponse(
    (response) => new URL(response.url()).pathname.endsWith("/link-files"),
    { timeout: GESTURE_BUDGET_MS },
  );
  const row = monitoredMenu(page).getByRole("menuitem", {
    name: ACTION_LINK_MY_FILES,
    exact: true,
  });
  await expect(row, `the menu offers no "${ACTION_LINK_MY_FILES}" row`).toBeVisible();
  await row.click();

  const response = await answered;
  const body = await response.json().catch(() => null);
  expect(
    body?.jobId,
    `the route answered ${JSON.stringify(body)} with no job id, so nothing could follow the run it started`,
  ).toBeTruthy();
  return body;
}

const promptFor = (page, root) => page.locator(`[data-root="${root}"]`);

/** Presses `control` under one folder and answers with the outcome the server gave its save. */
async function savedBy(page, control) {
  const answered = page.waitForResponse(
    (response) =>
      new URL(response.url()).pathname.endsWith("/addressing/folder-mappings") &&
      response.request().method() === "PUT",
  );
  await control.click();
  return (await (await answered).json()).outcome;
}

/** Saves `path` under one folder's prompt and answers with the outcome the server gave. */
async function statePath(page, prompt, path) {
  await prompt.getByRole("textbox").fill(path);
  return savedBy(page, prompt.getByRole("button", { name: FOLDER_AGREEMENT_SAVE }));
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
    await followJob(api, (await pressLinkFiles(page)).jobId, "the link-files run");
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
    // The library paths are open, because this one needs a path.
    await visit(page, `${baseUrl}${SETTINGS_PAGE_PATH}`, prompt, "the settings page");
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

  await test.step("the stated path stays after a reload, and can be removed", async () => {
    const show = page.getByRole("button", {
      name: `${LIBRARY_PATHS_SHOW} ${LIBRARY_PATHS_CARD}`,
      exact: true,
    });
    await visit(page, `${baseUrl}${SETTINGS_PAGE_PATH}`, show, "the settings page");
    await show.click();
    await expect(prompt.getByText(WHISPARR_DATA_MOUNT, { exact: true })).toBeVisible();

    await prompt.getByRole("button", { name: new RegExp(`^${ROW_CHANGE} `) }).click();
    const remove = prompt.getByRole("button", { name: FOLDER_AGREEMENT_WITHDRAW });
    expect(await savedBy(page, remove)).toBe("removed");
    await expect(prompt.getByText(WHISPARR_DATA_MOUNT, { exact: true })).toHaveCount(0);
  });

  await test.step("the instance holds a second file once a library path agrees with its root", async () => {
    await owned.ownAnother();
    await addCoveLibraryRoot(api, COVE_MEDIA_ROOT, COVE_ROOTS);
    await setUpForSync(api, isolatedCove);

    const control = page.getByRole("button", { name: WHISPARR_MONITORED }).first();
    await visit(page, `${baseUrl}/studio/${String(studio.id)}`, control, "the studio detail page");
    await control.click();
    await linkFromTheMenu(`${run} again`);
  });
});
