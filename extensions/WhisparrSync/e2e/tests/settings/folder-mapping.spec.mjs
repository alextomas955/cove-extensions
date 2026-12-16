// The path an operator states for a library folder Whisparr could not be shown to hold, driven from
// the settings page against a running pair whose mounts differ on purpose.
//
// What this establishes. That the setup check names the instance's root while no Cove library path
// agrees with it, that a stated path is refused until a probe resolves the folder under it, that one
// which does resolve passes the check and makes the next run hand the instance the file, and that
// the path in force can then be read back at the settings page and withdrawn there. The evidence
// that the run handed the file over is the instance's own file rows for the seeded entry: not this
// product's answer and not the line the run reports about itself.
//
// What it does not establish. Nothing about more than one candidate resolving. A stated path builds
// exactly one candidate, so that outcome cannot arise through the save at all, and this harness has
// one filesystem and could not arrange two places holding the file even where it could.
//
// THE ARRANGEMENT. The instance mounts the library's volume at a path of its own and roots its
// catalogue under it, and no Cove library path names that root. Every path the product forms from
// the roots the instance declares is therefore one the instance cannot open, which is what fails
// the root folder check and leaves the prompt with something to ask about. The fixture is told not
// to wait for a ready setup, because this one cannot be ready before a path is stated.
//
// If this spec goes red, read the run log for a container-not-running line before debugging the
// product. A red end-to-end run in this repository is usually the Cove container dying rather than
// the code under test.
import { WHISPARR_DATA_MOUNT } from "@cove-extensions/e2e/whisparr";

import {
  SETUP_CHECK_NAME,
  SETUP_ROOT_NEEDS_A_STATED_PATH,
} from "../../../src/WhisparrSync.Ui/src/common/ui/copy.ts";
import {
  FOLDER_AGREEMENT_CHANGE,
  FOLDER_AGREEMENT_SAVE,
} from "../../../src/WhisparrSync.Ui/src/settings/settingsCopy.ts";
import { expect, setUpForSync, SPEC_BUDGET_MS, test } from "../../lib/connected-fixture.mjs";
import { SETTINGS_PAGE_PATH } from "../../lib/contract.mjs";
import { fileRowsAfter, monitorStudio, pressReflectOwned } from "../../lib/reflect-owned-steps.mjs";
import { checkSetupAgain, followJob, reportedLine, visit } from "../../lib/steps.mjs";
import { treeNameOf } from "../../lib/tree-steps.mjs";
import { ownedFileRows } from "../../lib/whisparr-sync-fixtures.mjs";

// What the prompt states, transcribed by hand from the shipped copy, because the wording is what is
// asserted. The controls the prompt is driven through are imported, because they are only found.
const FOLDER_NOTHING_RESOLVED =
  "Whisparr holds no file of the right size at any path Cove asked it about.";
const FOLDER_AGREEMENT_SETTLED = "Settled";

/** The volume as Cove reaches it, which is the library root the seeded file sits under. */
const COVE_SHARED = "/shared";

/** The instance's catalogue root, on its own mount of the volume. */
const WHISPARR_MEDIA_ROOT = `${WHISPARR_DATA_MOUNT}/media`;

/** A path the instance holds nothing at, so the save under it is refused rather than stored. */
const WRONG_MOUNT = "/nowhere/at/all";

const CONTROL_BUDGET_MS = 60_000;

test.describe.configure({ timeout: SPEC_BUDGET_MS });

/** The prompt for one Cove library folder, which the section keys by the folder it is about. */
const promptFor = (page, root) => page.locator(`li[data-root="${root}"]`);

/** Opens the settings page and waits for the prompt for `root` to be on it. */
async function visitPrompts(page, baseUrl, root) {
  const prompt = promptFor(page, root);
  await visit(page, baseUrl, SETTINGS_PAGE_PATH, prompt, "the settings page");
  await expect(
    prompt,
    `the settings page shows no prompt for ${root} within ${String(CONTROL_BUDGET_MS)}ms, so the run recorded nothing about it or the section never read what it recorded`,
  ).toBeVisible({ timeout: CONTROL_BUDGET_MS });
  return prompt;
}

/** Types `path` under one prompt and presses its own save, answering what the browser received. */
async function statePath(page, prompt, path) {
  // The field the path is typed into. Read before anything is typed, because a prompt that settled
  // keeps its field closed until the reader opens it, and a fill against a field that is not there
  // spends the whole budget waiting while the failure names the response that never came.
  const field = prompt.getByRole("textbox");

  // A folder that has settled asks for nothing, so its field stays closed until the reader opens
  // it. Opened here when it is, which is what a reader stating a different path does.
  const change = prompt.getByRole("button", { name: FOLDER_AGREEMENT_CHANGE, exact: true });
  if ((await change.count()) > 0 && (await field.count()) === 0) {
    await change.click();
  }

  await expect(
    field,
    `the prompt for this folder offers no path field, so there is nothing to state a path in. It reads "${String(
      await prompt.textContent(),
    )
      .replace(/\s+/g, " ")
      .trim()
      .slice(0, 200)}"`,
  ).toBeVisible({ timeout: CONTROL_BUDGET_MS });

  const answered = page.waitForResponse(
    (response) =>
      new URL(response.url()).pathname.endsWith("/addressing/folder-mappings") &&
      response.request().method() === "PUT",
    { timeout: CONTROL_BUDGET_MS },
  );
  await field.fill(path);
  await prompt.getByRole("button", { name: FOLDER_AGREEMENT_SAVE }).click();

  const response = await answered;
  const body = await response.json().catch(() => null);
  expect(
    body?.outcome,
    `the save answered ${String(response.status())} ${JSON.stringify(body)} with no outcome, so what it did about ${path} is not established`,
  ).toBeTruthy();
  return body;
}

test.use({ ownedMedia: true, instanceMount: WHISPARR_DATA_MOUNT, setupReady: false });

test("a root no library path agrees with fails the setup check, a path stated for it is refused until it resolves, the run then links, and the path can be read back and withdrawn", async ({
  page,
  baseUrl,
  connected,
  isolatedCove,
}) => {
  const { api, instance, owned, run, studio, studioMonitored } = connected;

  // The bound on the claim below, read off the instance. An entry already carrying a file would
  // make its rows after the run indistinguishable from its rows before it.
  expect(
    await ownedFileRows(instance, owned.entryId),
    "the seeded entry already holds a file, so a file found after the run would prove nothing",
  ).toEqual([]);

  const failed = await checkSetupAgain(page, baseUrl);
  expect(
    failed.items,
    `the setup check does not name ${WHISPARR_MEDIA_ROOT} as a root no Cove library path agrees with: ${JSON.stringify(failed)}`,
  ).toContainEqual(
    expect.objectContaining({
      kind: "rootFolders",
      state: "failed",
      subject: WHISPARR_MEDIA_ROOT,
      reason: "rootNotInCoveLibrary",
      agreement: "nothingResolved",
    }),
  );
  const rootRow = page.getByRole("listitem").filter({ hasText: SETUP_CHECK_NAME.rootFolders });
  for (const said of [
    WHISPARR_MEDIA_ROOT,
    SETUP_ROOT_NEEDS_A_STATED_PATH,
    FOLDER_NOTHING_RESOLVED,
  ]) {
    await expect(
      rootRow,
      "the checklist does not say which root failed and what to change",
    ).toContainText(said);
  }

  const prompt = await visitPrompts(page, baseUrl, COVE_SHARED);
  const asked = await prompt.textContent();
  expect(
    asked,
    `the prompt for ${COVE_SHARED} reads "${String(asked)}" rather than saying nothing resolved for it`,
  ).toContain(FOLDER_NOTHING_RESOLVED);
  // The seeded file carries this execution's own id, so a prompt naming it names the path the
  // instance was really asked about rather than any path at all.
  expect(
    asked,
    `the prompt for ${COVE_SHARED} names no path the instance could not see, so a reader is told nothing they can act on`,
  ).toContain(run);

  const refused = await statePath(page, prompt, WRONG_MOUNT);
  expect(
    refused.outcome,
    `stating ${WRONG_MOUNT} answered ${JSON.stringify(refused)}; the instance holds nothing there, so nothing may be stored on the strength of it having been typed`,
  ).toBe("refused");
  await expect(
    prompt,
    `the prompt for ${COVE_SHARED} went on a save that resolved nothing`,
  ).toBeVisible();
  await expect(
    prompt,
    `the prompt does not name ${WRONG_MOUNT} after the save, so a reader is not told what was put to the instance`,
  ).toContainText(WRONG_MOUNT);

  const stored = await statePath(page, prompt, WHISPARR_DATA_MOUNT);
  expect(
    stored.outcome,
    `stating the instance's own mount answered ${JSON.stringify(stored)}; the instance holds the library's volume there, so the probe resolves`,
  ).toBe("stored");
  await expect(
    prompt,
    `the line for ${COVE_SHARED} left the page once its path resolved, so the path in force can be neither reviewed nor withdrawn`,
  ).toBeVisible({ timeout: CONTROL_BUDGET_MS });
  await expect(
    prompt,
    `the line for ${COVE_SHARED} does not read as settled, so the page still reports a folder that is working as one that is not`,
  ).toContainText(FOLDER_AGREEMENT_SETTLED, { timeout: CONTROL_BUDGET_MS });
  await expect(
    prompt,
    `the line for ${COVE_SHARED} does not name ${WHISPARR_DATA_MOUNT}, so a reader cannot tell which path is in force`,
  ).toContainText(WHISPARR_DATA_MOUNT, { timeout: CONTROL_BUDGET_MS });

  // The stated path makes the root agree, which leaves the import webhook as the one check this
  // fixture did not arrange.
  await setUpForSync(api, isolatedCove);

  await monitorStudio(page, baseUrl, studio, studioMonitored);
  const linkedRun = await followJob(
    api,
    (await pressReflectOwned(page)).jobId,
    "the reflect-owned run",
  );

  const { settled: linked, value: rows, note } = await fileRowsAfter(instance, owned.entryId);
  expect(
    linked,
    `the run after the stated path reported "${String(reportedLine(linkedRun))}" and the instance holds no file for the entry the library named; its file rows last read ${note}`,
  ).toBe(true);
  const paths = rows.map((row) => String(row.relativePath ?? row.path));
  const treeName = await treeNameOf(isolatedCove.container, isolatedCove.sharedPath, run);
  expect(
    paths.filter((path) => path.split("/").pop() === treeName).length,
    `the instance holds ${String(paths.length)} file(s) for the entry, none of them ${treeName}, the tree's name for the one file the library named: ${paths.join(", ")}`,
  ).toBe(1);

  // The gesture the field's own helper describes: leave it blank and Cove works the path out
  // again. The field is not prefilled with the path in force, so pressing save is the whole of it.
  const settled = await visitPrompts(page, baseUrl, COVE_SHARED);
  const withdrawn = await statePath(page, settled, "");
  expect(
    withdrawn.outcome,
    `blanking the field under ${COVE_SHARED} answered ${JSON.stringify(withdrawn)}, so the stated path cannot be withdrawn the way the field says it can`,
  ).toBe("removed");
  await expect(
    settled,
    `the line for ${COVE_SHARED} is still on the page after its path was withdrawn, so the page's own re-read disagrees with what the save answered`,
  ).toBeHidden({ timeout: CONTROL_BUDGET_MS });
});
