// The fixture starts from a Whisparr where only the title search check warns, and each step breaks one
// setting, so the check that reads it is the only one that fails.
import { expect } from "@cove-extensions/e2e";
import { visit } from "@cove-extensions/e2e/visit";

import {
  SCOPE_FUTURE_SCENES,
  SETUP_CHECK_NAME,
  setupIncompleteReason,
} from "../../../src/WhisparrSync.Ui/src/common/ui/copy.ts";
import { WHISPARR_IN_WHISPARR_NOT_MONITORED } from "../../../src/WhisparrSync.Ui/src/monitoring/monitoringCopy.ts";
import {
  QUALITY_PROFILE_TITLE,
  SETTINGS_SAVED,
} from "../../../src/WhisparrSync.Ui/src/settings/settingsCopy.ts";
import {
  SETTING_FIX,
  SETUP_STEP_CHECKS,
  STATUS_TITLE,
} from "../../../src/WhisparrSync.Ui/src/settings/setup/setupCopy.ts";
import { SPEC_BUDGET_MS, test } from "../../lib/connected-fixture.mjs";
import { extensionRoute, SETTINGS_PAGE_PATH } from "../../lib/contract.mjs";
import {
  checkSetupAgain,
  hostDetailTabs,
  monitorStudio,
  whisparrTab,
} from "../../lib/page-steps.mjs";
import {
  changeIndexerSettings,
  changeMediaManagement,
  indexerSettings,
  mediaManagement,
  sceneResource,
} from "../../lib/whisparr-instance.mjs";
import { seedScene } from "../../lib/whisparr-sync-fixtures.mjs";

const CONTROL_BUDGET_MS = 60_000;

test.describe.configure({ timeout: SPEC_BUDGET_MS });

// Cove needs a metadata server for Whisparr's source, or that check warns and a reading never holds
// the broken check alone.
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

async function fixIt(page, { button, done }) {
  await page.getByRole("button", { name: button, exact: true }).click();
  await expect(page.getByText(done, { exact: true })).toBeVisible({ timeout: CONTROL_BUDGET_MS });
  await expect(page.getByRole("region", { name: STATUS_TITLE, exact: true })).toBeVisible();
}

test("a new Whisparr does not search by title, which blocks nothing, and the button turns on that search alone", async ({
  page,
  baseUrl,
  connected,
}) => {
  const { instance } = connected;
  const before = await indexerSettings(instance);

  const read = await checkSetupAgain(page, baseUrl);
  expect(read.ready).toBe(true);
  expect(read.items.filter((item) => item.state !== "passed")).toEqual([
    expect.objectContaining({
      kind: "titleSearch",
      state: "warning",
      reason: SETTING_FIX.titleSearch.reason,
    }),
  ]);
  await expect(page.getByText(SETTING_FIX.titleSearch.why, { exact: true })).toBeVisible();
  expect(await indexerSettings(instance), "a check changed Whisparr").toEqual(before);

  await fixIt(page, SETTING_FIX.titleSearch);
  expect(await indexerSettings(instance)).toEqual({ ...before, searchTitleOnly: true });
});

test("automatic folder renaming on or hard links off in Whisparr each fail only their own check, Cove refuses to change Whisparr, and the check's own button puts each right", async ({
  page,
  baseUrl,
  connected,
}) => {
  const { api, instance, studio, studioMonitored } = connected;

  await changeIndexerSettings(instance, { searchTitleOnly: true });
  // Renaming goes first because its sentence is the longer one, which the viewport check needs.
  await changeMediaManagement(instance, { autoRenameFolders: true });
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
  await visit(page, `${baseUrl}/studio/${String(studio.id)}`, control, "the studio detail page");
  await control.click();
  const menu = page.getByRole("menu", { name: WHISPARR_IN_WHISPARR_NOT_MONITORED });
  await expect(menu, "the control opened no menu").toBeVisible({ timeout: CONTROL_BUDGET_MS });
  // A disabled row's name carries the reason after its label.
  await expect(
    menu.getByRole("menuitem", { name: new RegExp(`^${SCOPE_FUTURE_SCENES}`) }),
  ).toBeDisabled();
  // Cove clips its entity hero, where the control sits. The panel around the menu is what must be
  // on screen: on a short window it scrolls the rows inside it. A ratio of one misses on a
  // fractional pixel.
  await expect(menu.locator("xpath=ancestor::*[parent::body]")).toBeInViewport({ ratio: 0.99 });
  // The box states the first sentence as its heading, apart from the rest.
  const whatToDo = blockSentence.slice(blockSentence.indexOf(". ") + 2);
  await expect(page.getByRole("status").filter({ hasText: whatToDo })).toBeInViewport({
    ratio: 0.99,
  });

  await expectOnlyFailing(page, baseUrl, "renaming", SETTING_FIX.renameFolders);
  await fixIt(page, SETTING_FIX.renameFolders);

  const linking = await mediaManagement(instance);
  await changeMediaManagement(instance, { copyUsingHardlinks: false });
  await expectOnlyFailing(page, baseUrl, "hardLinks", SETTING_FIX.hardLinks);
  await fixIt(page, SETTING_FIX.hardLinks);
  expect(
    await mediaManagement(instance),
    "the button changed another media management setting",
  ).toEqual(linking);

  await monitorStudio(page, baseUrl, studio, studioMonitored);
});

const CHOSEN_PROFILE = "Cove E2E chosen profile";

test("a chosen quality profile stays chosen after a reload, and an add takes it", async ({
  page,
  baseUrl,
  connected,
}) => {
  const { api, instance } = connected;
  const { id: _, ...template } = (await instance.get("/api/v5/qualityprofile")).json[0];
  const created = await instance.post("/api/v5/qualityprofile", {
    ...template,
    name: CHOSEN_PROFILE,
  });
  expect(created.status, `the instance refused the profile: ${created.text}`).toBe(201);
  const profileId = created.json.id;
  const profile = page.getByRole("combobox", { name: QUALITY_PROFILE_TITLE, exact: true });

  await test.step("what is saved is there after a reload", async () => {
    await visit(page, `${baseUrl}${SETTINGS_PAGE_PATH}`, profile, "the settings page");
    await expect(profile).toBeEnabled({ timeout: CONTROL_BUDGET_MS });
    await profile.selectOption({ label: CHOSEN_PROFILE });
    await page.getByRole("button", { name: "Save changes" }).click();
    await expect(page.getByText(SETTINGS_SAVED, { exact: true })).toBeVisible({
      timeout: CONTROL_BUDGET_MS,
    });

    await visit(page, `${baseUrl}${SETTINGS_PAGE_PATH}`, profile, "the settings page");
    await expect(profile).toBeEnabled({ timeout: CONTROL_BUDGET_MS });
    await expect(profile).toHaveValue(String(profileId));
  });

  await test.step("Whisparr holds the added scene under it", async () => {
    const absent = await seedScene(api, "Absent");
    const tabs = hostDetailTabs(page);
    await visit(page, `${baseUrl}/video/${String(absent.id)}`, tabs, "the video page");
    await whisparrTab(page).click();
    await page
      .getByTestId("media-detail-layout-sidebar")
      .getByRole("button", { name: "Add to Whisparr", exact: true })
      .click();
    await expect
      .poll(async () => (await sceneResource(instance, absent.remoteId))?.qualityProfileId, {
        timeout: CONTROL_BUDGET_MS,
      })
      .toBe(profileId);
  });
});
