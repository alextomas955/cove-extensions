// Core rename, undo and live-preview coverage driven through the UI rather than the REST API.
// "Rename selected" raises a native confirm() carrying the real computed preview text, while "Undo
// last rename" opens an in-app React modal, not a native dialog.
//
// `@smoke` marks the tests spanning install, enable, rename and undo, one per contract in the
// cheapest file that carries it. `ci.yml` selects them with `--grep @smoke` on its newest-GA leg.
// It is a selection, never a tier: every one of these runs in the full suite too.
import { test, expect, seedVideo, ROUTE } from "../lib/renamer-fixtures.mjs";
import { VideosPage } from "@cove-extensions/e2e/pages/videos-page";
import { RenamerSettingsPage } from "../lib/pages/renamer-settings-page.mjs";
import { assertRenamedTo, assertRestoredTo, basename } from "../lib/rename-assertions.mjs";

test("editing the filename template updates the live preview and enables Save", async ({
  page,
  baseUrl,
}) => {
  const errors = [];
  page.on("pageerror", (err) => errors.push(err.message));

  const settingsPage = new RenamerSettingsPage(page, baseUrl);
  await settingsPage.goto();

  await expect(settingsPage.filenameTemplateInput).toBeVisible();
  await settingsPage.setFilenameTemplate("$title-e2e-ui-marker");

  await expect(settingsPage.liveVideoSampleCard()).toContainText("e2e-ui-marker", {
    timeout: 10_000,
  });
  await expect(settingsPage.unsavedChangesIndicator).toBeVisible();
  await expect(settingsPage.saveChangesButton).toBeVisible();

  expect(errors, `Unexpected console errors: ${errors.join("; ")}`).toEqual([]);
});

// The names come from the engine: the template each button puts in the field is planned against an item
// that has a title and none of the tokens the presets put before it.
test("every preset starts the name with the title when the item has no studio, date or performers", async ({
  page,
  harness,
  baseUrl,
  api,
}) => {
  const destName = `preset-${Date.now()}.mp4`;
  const video = await seedVideo({ container: harness.container, baseUrl, destName });
  expect((await api.put(`/api/videos/${video.id}`, { Title: "Only A Title" })).ok).toBe(true);

  const settingsPage = new RenamerSettingsPage(page, baseUrl);
  await settingsPage.goto();
  await expect(settingsPage.presetButtons).not.toHaveCount(0);

  for (const preset of await settingsPage.presetButtons.all()) {
    await preset.click();
    const template = await settingsPage.filenameTemplateInput.inputValue();
    const planned = await api.post(`${ROUTE}/scan-rows`, {
      Options: JSON.stringify({ FilenameTemplate: template }),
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
  // Answered here, because a real run would rename every item on this worker's shared instance.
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

  // Read once the confirmed start has been answered, so a start that Cancel made is in the count.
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
    const video = await seedVideo({ container: harness.container, baseUrl });
    const originalFilename = video.files[0].path.split("/").pop();
    const originalPath = video.files[0].path;

    // A title of letters and spaces only passes through the sanitizer unchanged, so the exact
    // resulting basename can be asserted rather than only "the path changed".
    const title = "Core Path Rename Test";
    const expectedBasename = `${title}.mp4`;

    const settingsPage = new RenamerSettingsPage(page, baseUrl);
    await settingsPage.goto();
    await settingsPage.setFilenameTemplate("$title");
    await settingsPage.save();

    const videosPage = new VideosPage(page, baseUrl);
    await videosPage.goto();
    // Select the card by its filename before setting a Title: the grid card's accessible name follows
    // the item's title once one is set, so selecting first keeps the filename-based lookup valid.
    await videosPage.selectCard(originalFilename);

    const setTitle = await api.put(`/api/videos/${video.id}`, { Title: title });
    expect(setTitle.ok).toBe(true);

    const dialogMessages = await videosPage.renameSelected();
    expect(dialogMessages[0]).toContain(originalFilename);

    await assertRenamedTo({
      api,
      container: harness.container,
      videoId: video.id,
      expectedBasename,
      originalPath,
    });

    await settingsPage.goto();
    await settingsPage.undoLastRename();

    await assertRestoredTo({ api, container: harness.container, videoId: video.id, originalPath });

    // The grid labels a card by its title once one is set.
    await videosPage.goto();
    await expect(page.getByRole("link", { name: `Open video ${title}` })).toBeVisible();
  },
);
