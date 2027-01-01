// `@smoke` marks the tests that CI runs against the newest Cove release. The full run includes them too.
import { test, expect, seedVideo, ROUTE } from "../lib/renamer-fixtures.mjs";
import { VideosPage } from "../lib/pages/videos-page.mjs";
import { RenamerSettingsPage } from "../lib/pages/renamer-settings-page.mjs";
import { assertRenamedTo, assertRestoredTo, basename } from "../lib/rename-assertions.mjs";

test("editing the filename template updates the live preview and enables Save", async ({
  page,
  baseUrl,
}) => {
  const settingsPage = new RenamerSettingsPage(page, baseUrl);
  await settingsPage.goto();

  await expect(settingsPage.filenameTemplateInput).toBeVisible();
  await settingsPage.setFilenameTemplate("$title-e2e-ui-marker");

  await expect(settingsPage.liveVideoSampleCard()).toContainText("e2e-ui-marker");
  await expect(settingsPage.saveChangesButton).toBeEnabled();
});

test("a selected token goes into the template field that had the cursor last, and the live preview shows it", async ({
  page,
  baseUrl,
}) => {
  const settingsPage = new RenamerSettingsPage(page, baseUrl);
  await settingsPage.goto();
  const before = await settingsPage.filenameTemplateInput.inputValue();

  await settingsPage.setKindFolder("Videos", "by ");
  await settingsPage.tokenButton("$director").click();
  await expect(settingsPage.kindFolderInput("Videos")).toHaveValue("by { - $director}");
  await expect(settingsPage.filenameTemplateInput).toHaveValue(before);
  await expect(settingsPage.liveVideoSampleCard()).toContainText("by - Alex Poe /");

  // That field is gone now, so the token goes into the filename.
  await settingsPage.excludeKind("Videos");
  await settingsPage.tokenButton("$bitrate").click();
  await expect(settingsPage.filenameTemplateInput).toHaveValue(/\{ \[\$bitrate\]\}/);
  await expect(settingsPage.liveVideoSampleCard()).toContainText("[12000]");
});

test("every preset starts the name with the title when the item has no studio, date or performers", async ({
  page,
  harness,
  baseUrl,
  api,
}) => {
  const destName = `preset-${Date.now()}.mp4`;
  const video = await seedVideo(harness, { destName });
  expect((await api.put(`/api/videos/${video.id}`, { Title: "Only A Title" })).ok).toBe(true);

  const settingsPage = new RenamerSettingsPage(page, baseUrl);
  await settingsPage.goto();
  await expect(settingsPage.presetButtons).not.toHaveCount(0);

  for (const preset of await settingsPage.presetButtons.all()) {
    // The first preset is the default template, so without this a dead button would pass.
    const marker = "$title-before-preset";
    await settingsPage.setFilenameTemplate(marker);
    await preset.click();
    await expect(settingsPage.filenameTemplateInput).not.toHaveValue(marker);
    const template = await settingsPage.filenameTemplateInput.inputValue();
    const planned = await api.post(`${ROUTE}/scan-rows`, {
      Options: { FilenameTemplate: template },
      Query: destName,
    });
    expect(planned.json.rows, planned.text).toHaveLength(1);
    expect(basename(planned.json.rows[0].newFullPath), template).toMatch(/^Only A Title/);
  }
});

test("Rename all files asks first: Cancel starts nothing and confirming starts one rename", async ({
  page,
  baseUrl,
  restoredOptions: _restoredOptions,
}) => {
  // Answered here, because a real run would rename every video of this worker's Cove.
  let starts = 0;
  await page.route("**/renamer-library", async (route) => {
    starts += 1;
    await route.fulfill({ status: 500, contentType: "text/plain", body: "induced failure" });
  });

  const settingsPage = new RenamerSettingsPage(page, baseUrl);
  await settingsPage.goto();

  await settingsPage.renameAllButton.click();
  await settingsPage.renameAllDialog.getByRole("button", { name: "Cancel" }).click();
  await expect(settingsPage.renameAllDialog).toBeHidden();

  await settingsPage.renameAllButton.click();
  await settingsPage.renameAllConfirmButton.click();
  await expect(settingsPage.renameAllDialog).toBeHidden();
  await expect(page.getByText(/induced failure/)).toBeVisible();

  // Read after the confirmed start, so a start made by Cancel would be in the count.
  expect(starts).toBe(1);
});

test(
  "clicking Save changes persists a settings edit across a page reload",
  { tag: "@smoke" },
  async ({ page, baseUrl, restoredOptions: _restoredOptions }) => {
    const settingsPage = new RenamerSettingsPage(page, baseUrl);
    await settingsPage.goto();

    await settingsPage.setFilenameTemplate("$title-e2e-save-marker");
    await settingsPage.save();

    await page.reload();
    await expect(settingsPage.filenameTemplateInput).toHaveValue("$title-e2e-save-marker");
  },
);

test(
  "selecting a video and clicking Rename selected renames it on disk and in the DB; Undo restores it",
  { tag: "@smoke" },
  async ({ page, harness, baseUrl, api, restoredOptions: _restoredOptions }) => {
    const video = await seedVideo(harness);
    const originalPath = video.files[0].path;

    const stamp = String(Date.now());
    const title = `Core Path Rename ${stamp}`;
    const setTitle = await api.put(`/api/videos/${video.id}`, { Title: title });
    expect(setTitle.ok).toBe(true);

    const settingsPage = new RenamerSettingsPage(page, baseUrl);
    await settingsPage.goto();
    await settingsPage.setFilenameTemplate("$title");
    await settingsPage.save();

    const videosPage = new VideosPage(page, baseUrl);
    await videosPage.goto({ search: stamp });
    await expect(videosPage.selectItemButtons).toHaveCount(1);
    await videosPage.selectFirstCards(1);

    expect(await videosPage.renameSelected()).toContain(basename(originalPath));

    const renamedPath = await assertRenamedTo({
      api,
      container: harness.container,
      videoId: video.id,
      expectedBasename: `${title}.mp4`,
      originalPath,
    });

    await settingsPage.goto();
    await settingsPage.undoLastRename();

    await assertRestoredTo({
      api,
      container: harness.container,
      videoId: video.id,
      originalPath,
      renamedPath,
    });
  },
);
