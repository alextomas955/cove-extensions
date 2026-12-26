// The setup check against a live instance whose own settings are changed under it. The fixture
// starts from an instance that passes every check, and each step breaks one setting, so the check
// that reads it is the only one that fails.
import { randomUUID } from "node:crypto";

import { WHISPARR_APP_USER } from "@cove-extensions/e2e/whisparr";

import {
  SCOPE_FUTURE_SCENES,
  SETUP_CHECK_NAME,
  setupIncompleteReason,
  WHISPARR_IN_WHISPARR_NOT_MONITORED,
} from "../../../src/WhisparrSync.Ui/src/common/ui/copy.ts";
import {
  defaultChoice,
  goneFromWhisparr,
  QUALITY_PROFILE_TITLE,
  ROOT_FOLDER_TITLE,
  SETTING_FIX,
  SETTINGS_SAVED,
  SETUP_STEP_CHECKS,
  STATUS_TITLE,
} from "../../../src/WhisparrSync.Ui/src/settings/settingsCopy.ts";
import {
  expect,
  seedCoveStudio,
  seedCoveVideo,
  SPEC_BUDGET_MS,
  test,
} from "../../lib/connected-fixture.mjs";
import { extensionRoute, SETTINGS_PAGE_PATH, STASHDB_ENDPOINT } from "../../lib/contract.mjs";
import { monitorStudio, setHardLinks, setRenameFolders } from "../../lib/reflect-owned-steps.mjs";
import { checkSetupAgain, hostDetailTabs, visit } from "../../lib/steps.mjs";
import { mediaManagement } from "../../lib/whisparr-sync-fixtures.mjs";

const CONTROL_BUDGET_MS = 60_000;

test.describe.configure({ timeout: SPEC_BUDGET_MS });

// Cove needs a metadata server for the instance's source, or that check warns and a
// reading never holds the broken check alone.
test.use({ stashdbStub: true });

/** Runs the check again and asserts that only the named check fails, and that the current step lists it. */
async function expectOnlyFailing(page, baseUrl, kind, { reason, why }) {
  const failed = await checkSetupAgain(page, baseUrl);
  expect(
    failed.items.filter((item) => item.state !== "passed"),
    `with ${kind} broken, the fresh check read ${JSON.stringify(failed)}`,
  ).toEqual([expect.objectContaining({ kind, state: "failed", reason })]);
  expect(failed.ready).toBe(false);

  const step = page.locator('li[aria-current="step"]');
  await expect(step, "the setup card shows no current step").toHaveCount(1);
  await expect(step.getByRole("heading", { name: SETUP_STEP_CHECKS })).toBeVisible();
  await expect(step).toContainText(SETUP_CHECK_NAME[kind]);
  await expect(
    step,
    "the current step does not say what is wrong in Whisparr, so a reader cannot fix it",
  ).toContainText(why);
}

/** Presses the failed check's own button, and waits for the reading that passes. */
async function fixIt(page, { button, done }) {
  await page.getByRole("button", { name: button, exact: true }).click();
  await expect(page.getByText(done, { exact: true })).toBeVisible({ timeout: CONTROL_BUDGET_MS });
  await expect(page.getByRole("region", { name: STATUS_TITLE, exact: true })).toBeVisible();
}

test("automatic folder renaming on or hard links off in Whisparr each fail only their own check, Cove refuses to change Whisparr, and the check's own button puts each right", async ({
  page,
  baseUrl,
  connected,
}) => {
  const { api, instance, studio, studioMonitored } = connected;

  // Renaming goes first because its sentence is the longer one, which the viewport check needs.
  await setRenameFolders(instance, true);
  await expectOnlyFailing(page, baseUrl, "renaming", SETTING_FIX.renameFolders);
  const blockSentence = setupIncompleteReason("renaming");

  const refused = await api.post(extensionRoute(`entity/studio/${String(studio.id)}/monitor`), {
    scope: null,
  });
  expect(
    { status: refused.status, code: refused.json?.code ?? null },
    `monitoring the studio with folder renaming on answered ${refused.text.slice(0, 300)}`,
  ).toEqual({ status: 409, code: "SETUP_INCOMPLETE" });
  expect(
    await studioMonitored(),
    "the refused request still monitored the studio in Whisparr",
  ).toBe(false);

  const control = page
    .getByRole("button", { name: new RegExp(`^${WHISPARR_IN_WHISPARR_NOT_MONITORED}`) })
    .first();
  await visit(page, baseUrl, `/studio/${String(studio.id)}`, control, "the studio detail page");
  await control.click();
  const menu = page.getByRole("menu", { name: WHISPARR_IN_WHISPARR_NOT_MONITORED });
  await expect(menu, "the control opened no menu").toBeVisible({ timeout: CONTROL_BUDGET_MS });
  // A disabled row's name carries the reason after its label.
  await expect(
    menu.getByRole("menuitem", { name: new RegExp(`^${SCOPE_FUTURE_SCENES}`) }),
  ).toBeDisabled();
  // The host clips its entity hero, where the control sits. The panel around the menu is what must
  // be on screen: on a short window it scrolls the rows inside it. A ratio of one misses on a
  // fractional pixel.
  await expect(menu.locator("xpath=..")).toBeInViewport({ ratio: 0.99 });
  // The box states the first sentence as its heading, apart from the rest.
  const whatToDo = blockSentence.slice(blockSentence.indexOf(". ") + 2);
  await expect(page.getByRole("status").filter({ hasText: whatToDo })).toBeInViewport({
    ratio: 0.99,
  });

  await expectOnlyFailing(page, baseUrl, "renaming", SETTING_FIX.renameFolders);
  await fixIt(page, SETTING_FIX.renameFolders);

  const linking = await mediaManagement(instance);
  await setHardLinks(instance, false);
  await expectOnlyFailing(page, baseUrl, "hardLinks", SETTING_FIX.hardLinks);
  await fixIt(page, SETTING_FIX.hardLinks);
  expect(
    await mediaManagement(instance),
    "the button changed another media management setting",
  ).toEqual({ ...linking, enableMediaInfo: false });

  await monitorStudio(page, baseUrl, studio, studioMonitored);
});

const CHOSEN_PROFILE = "Cove E2E chosen profile";
const CHOSEN_ROOT = "/shared/archive";

/** Puts a second quality profile and a second root folder on the instance, and answers their ids. */
async function seedSecondChoices(instance, container) {
  const { id: _, ...template } = (await instance.get("/api/v5/qualityprofile")).json[0];
  const profile = await instance.post("/api/v5/qualityprofile", {
    ...template,
    name: CHOSEN_PROFILE,
  });
  expect(profile.status, `the instance refused the profile: ${profile.text}`).toBe(201);

  await container.exec(["mkdir", "-p", CHOSEN_ROOT], { user: "root" });
  await container.exec(["chown", WHISPARR_APP_USER, CHOSEN_ROOT], { user: "root" });
  const root = await instance.post("/api/v5/rootfolder", { path: CHOSEN_ROOT });
  expect(root.status, `the instance refused the root folder: ${root.text}`).toBe(201);
  return { profileId: profile.json.id, rootId: root.json.id };
}

test.describe("what an add names in Whisparr", () => {
  // The library file and the first root folder are then under /shared, which both products reach.
  test.use({ ownedMedia: true });

  // The sealed instance resolves every add against a metadata service it cannot reach, so none ends
  // in an entry that shows its profile and folder. Cove refuses an add whose choice is gone and
  // names that choice, which shows that the add took it rather than the instance's first.
  test("a chosen quality profile and root folder stay chosen after a reload, and an add takes them", async ({
    page,
    baseUrl,
    connected,
  }) => {
    const { api, instance, run, whisparr } = connected;
    const { profileId, rootId } = await seedSecondChoices(instance, whisparr.container);
    const profile = page.getByRole("combobox", { name: QUALITY_PROFILE_TITLE, exact: true });
    const rootFolder = page.getByRole("combobox", { name: ROOT_FOLDER_TITLE, exact: true });
    const save = async () => {
      await page.getByRole("button", { name: "Save changes" }).click();
      await expect(page.getByText(SETTINGS_SAVED, { exact: true })).toBeVisible({
        timeout: CONTROL_BUDGET_MS,
      });
    };

    await test.step("Check again finds both, and what is saved is there after a reload", async () => {
      const checked = await checkSetupAgain(page, baseUrl);
      expect(checked.ready, `the fresh check read ${JSON.stringify(checked)}`).toBe(true);
      await expect(rootFolder).toBeEnabled({ timeout: CONTROL_BUDGET_MS });

      await profile.selectOption({ label: CHOSEN_PROFILE });
      await rootFolder.selectOption(CHOSEN_ROOT);
      await save();

      await visit(page, baseUrl, SETTINGS_PAGE_PATH, rootFolder, "the settings page");
      await expect(rootFolder).toBeEnabled({ timeout: CONTROL_BUDGET_MS });
      await expect(profile).toHaveValue(String(profileId));
      await expect(rootFolder).toHaveValue(CHOSEN_ROOT);
    });

    await test.step("an add asks for the chosen profile", async () => {
      expect((await instance.delete(`/api/v5/qualityprofile/${String(profileId)}`)).ok).toBe(true);
      const absent = await seedCoveVideo(api, {
        title: `Absent ${run}`,
        remoteIds: [{ endpoint: STASHDB_ENDPOINT, remoteId: randomUUID() }],
      });
      const tabs = hostDetailTabs(page);
      await visit(page, baseUrl, `/video/${String(absent.id)}`, tabs, "the video page");
      await page.getByRole("tab", { name: "Whisparr", exact: true }).first().click();
      await page
        .getByTestId("media-detail-layout-sidebar")
        .getByRole("button", { name: "Add to Whisparr", exact: true })
        .click();
      await expect(
        page.getByText(`${CHOSEN_PROFILE} is no longer in Whisparr.`).first(),
      ).toBeVisible({ timeout: CONTROL_BUDGET_MS });
    });

    await test.step("a studio with no files asks for the chosen root folder", async () => {
      const gone = page.getByRole("option", { name: goneFromWhisparr(CHOSEN_PROFILE) });
      await visit(page, baseUrl, SETTINGS_PAGE_PATH, rootFolder, "the settings page");
      await expect(gone).toHaveCount(1, { timeout: CONTROL_BUDGET_MS });
      const first = (await instance.get("/api/v5/qualityprofile")).json[0];
      await profile.selectOption({ label: defaultChoice(first.name) });
      await save();

      expect((await instance.delete(`/api/v5/rootfolder/${String(rootId)}`)).ok).toBe(true);
      const studio = await seedCoveStudio(api, {
        name: `Absent Studio ${run}`,
        remoteIds: [{ endpoint: STASHDB_ENDPOINT, remoteId: randomUUID() }],
      });
      const refused = await api.post(extensionRoute(`entity/studio/${String(studio.id)}/monitor`), {
        scope: null,
      });
      expect(refused.json, `the add answered ${refused.text.slice(0, 300)}`).toMatchObject({
        refusal: "chosenRootFolderGone",
        goneChoice: CHOSEN_ROOT,
      });
    });
  });
});
