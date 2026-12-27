// The dialog-mode overlay (`useOverlayKeys` with `nav:"dialog"`) as wired into Renamer's dry-run
// modal, driven through the real primitive rather than a rebuilt trap. Only a real browser moves focus
// on Tab.
import { test, expect, seedVideo } from "../lib/renamer-fixtures.mjs";
import { RenamerSettingsPage } from "../lib/pages/renamer-settings-page.mjs";

// The dry run lists every video on the shared Cove, and each row takes a Tab stop, so the length of one
// round is not known. This only stops a round that never closes.
const MAX_TAB_PRESSES = 200;

test("the dialog traps Tab focus, wraps at both ends, and Escape restores focus to the opener", async ({
  page,
  harness,
  baseUrl,
  api,
  restoredOptions: _restoredOptions,
}) => {
  // A "$title" template over a titled video guarantees at least one will-change row, so the footer's
  // rename button is enabled and takes part in the Tab order.
  const video = await seedVideo({ container: harness.container, baseUrl });
  await api.put(`/api/videos/${video.id}`, { Title: `Dialog A11y ${Date.now()}` });

  const settings = new RenamerSettingsPage(page, baseUrl);
  await settings.goto();
  // Saved before the dry run opens, because the modal offers its rename only when the rows describe
  // the settings a rename would use.
  await settings.ensureFilenameTemplate("$title");
  await settings.openDryRun();
  await expect(settings.dryRunRenameButton).toBeEnabled({ timeout: 90_000 });

  await expect(settings.dryRunDialog).toHaveAttribute("aria-modal", "true");

  const dialogHoldsFocus = () =>
    settings.dryRunDialog.evaluate((dialog) => dialog.contains(document.activeElement));
  const renameButtonHasFocus = () =>
    settings.dryRunRenameButton.evaluate((button) => button === document.activeElement);
  expect(await dialogHoldsFocus(), "the dialog did not take focus when it opened").toBe(true);

  // A round starts at the rename button because it stays in the page. The rows come and go while focus
  // scrolls the table.
  await settings.dryRunRenameButton.focus();
  for (const key of ["Tab", "Shift+Tab"]) {
    let presses = 0;
    let returned = false;
    while (!returned && presses < MAX_TAB_PRESSES) {
      await page.keyboard.press(key);
      presses++;
      expect(await dialogHoldsFocus(), `focus left the dialog on ${key}`).toBe(true);
      returned = await renameButtonHasFocus();
    }
    expect(returned, `${key} did not bring focus round to the rename button`).toBe(true);
    expect(presses, `${key} did not move focus`).toBeGreaterThan(1);
  }

  await page.keyboard.press("Escape");
  await expect(settings.dryRunDialog).toBeHidden();
  await expect(settings.dryRunButton).toBeFocused();
});
