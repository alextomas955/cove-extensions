// Only a real browser moves the focus on Tab.
import { test, expect, seedVideo } from "../lib/renamer-fixtures.mjs";
import { RenamerSettingsPage } from "../lib/pages/renamer-settings-page.mjs";
import { VideosPage } from "../lib/pages/videos-page.mjs";

// The number of rows is not known. This only stops a round that never closes.
const MAX_TAB_PRESSES = 200;

// More rows than the table shows at once, so that Tab has to scroll it.
const VIDEOS = 14;

test("the dialog traps Tab focus, wraps at both ends, and Escape restores focus to the opener", async ({
  page,
  harness,
  baseUrl,
  api,
  restoredOptions: _restoredOptions,
}) => {
  for (let i = 1; i <= VIDEOS; i++) {
    const video = await seedVideo(harness);
    await api.put(`/api/videos/${video.id}`, { Title: `Dialog A11y ${i} ${Date.now()}` });
  }

  const settings = new RenamerSettingsPage(page, baseUrl);
  await settings.goto();
  // Saved first, because the dialog offers the rename only for saved settings.
  await settings.ensureFilenameTemplate("$title");
  await settings.openDryRun();
  await expect(settings.dryRunRenameButton).toBeEnabled();

  await expect(settings.dryRunDialog).toHaveAttribute("aria-modal", "true");

  const dialogHoldsFocus = () =>
    settings.dryRunDialog.evaluate((dialog) => dialog.contains(document.activeElement));
  const renameButtonHasFocus = () =>
    settings.dryRunRenameButton.evaluate((button) => button === document.activeElement);
  expect(await dialogHoldsFocus(), "the dialog did not take focus when it opened").toBe(true);

  // The column names stay at the top while the rows scroll under them.
  const columnNames = settings.dryRunDialog.getByText("Current name", { exact: true });
  const focusIsUnderTheNames = () =>
    columnNames.evaluate((names) => {
      const list = names.parentElement.parentElement;
      const focused = document.activeElement;
      return (
        list.contains(focused) &&
        focused.getBoundingClientRect().top < names.getBoundingClientRect().bottom - 1
      );
    });

  // Starts at the rename button, which stays in the page. The rows come and go while the table scrolls.
  await settings.dryRunRenameButton.focus();
  for (const key of ["Tab", "Shift+Tab"]) {
    let presses = 0;
    let returned = false;
    while (!returned && presses < MAX_TAB_PRESSES) {
      await page.keyboard.press(key);
      presses++;
      expect(await dialogHoldsFocus(), `focus left the dialog on ${key}`).toBe(true);
      expect(await focusIsUnderTheNames(), `${key} moved the focus under the names`).toBe(false);
      returned = await renameButtonHasFocus();
    }
    expect(returned, `${key} did not bring focus round to the rename button`).toBe(true);
    expect(presses, `${key} did not move focus`).toBeGreaterThan(1);
  }

  await page.keyboard.press("Escape");
  await expect(settings.dryRunDialog).toBeHidden();
  await expect(settings.dryRunButton).toBeFocused();
});

test("Cancel and Escape in the Rename selected dialog keep the selection and put the focus back on its button", async ({
  page,
  harness,
  baseUrl,
  api,
}) => {
  const stamp = String(Date.now());
  const video = await seedVideo(harness);
  expect((await api.put(`/api/videos/${video.id}`, { Title: `Dialog Focus ${stamp}` })).ok).toBe(
    true,
  );

  const videosPage = new VideosPage(page, baseUrl);
  await videosPage.goto({ search: stamp });
  await videosPage.selectFirstCards(1);

  // Cove disables the pressed button while the handler runs, which moves the focus off it.
  for (const key of ["Enter", "Escape"]) {
    const dialog = await videosPage.openRenameDialog();
    await expect(dialog.getByRole("button", { name: "Cancel" })).toBeFocused();
    await page.keyboard.press(key);
    await expect(dialog).toBeHidden();
    await expect(videosPage.renameSelectedButton).toBeFocused();
  }
});
