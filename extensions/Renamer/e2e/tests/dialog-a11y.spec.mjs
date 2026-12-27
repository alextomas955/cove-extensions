// The dialog-mode overlay (`useOverlayKeys` with `nav:"dialog"`) as wired into Renamer's dry-run
// modal, driven through the real primitive rather than a rebuilt trap. Only a real browser moves focus
// on Tab.
import { test, expect, seedVideo } from "../lib/renamer-fixtures.mjs";
import { RenamerSettingsPage } from "../lib/pages/renamer-settings-page.mjs";

// More presses than the dialog has controls, so the run must cross the end of the panel and wrap.
// Naming the panel's own focusable set here would be a copy of the trap's query, which would keep
// passing against a different set once the trap's changed.
const TABS_PAST_THE_END = 12;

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

  for (const key of ["Tab", "Shift+Tab"]) {
    for (let press = 0; press < TABS_PAST_THE_END; press++) {
      await page.keyboard.press(key);
      await expect(
        settings.dryRunDialog.locator(":focus"),
        `focus left the dialog on ${key} press ${String(press + 1)}`,
      ).toHaveCount(1);
    }
  }

  await page.keyboard.press("Escape");
  await expect(settings.dryRunDialog).toBeHidden();
  await expect(settings.dryRunButton).toBeFocused();
});
