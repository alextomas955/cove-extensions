// @ts-check
// Pausing the downloads from the settings page, and a search on other pages during a pause. The
// requests are answered here, so no Whisparr is started.
import { randomUUID } from "node:crypto";

import { expect } from "@cove-extensions/e2e";
import { visit } from "@cove-extensions/e2e/visit";

import {
  DOWNLOADS_ON,
  DOWNLOADS_PAUSED,
  monitoringView,
  SETUP_READY,
  STORED_SETTINGS,
} from "../../../src/WhisparrSync.Ui/src/common/lib/testAnswers.ts";
import { WHISPARR_MONITORED } from "../../../src/WhisparrSync.Ui/src/monitoring/monitoringCopy.ts";
import {
  DOWNLOADS_ARE_ON,
  PAUSE_DOWNLOADS,
  RESUME_DOWNLOADS,
} from "../../../src/WhisparrSync.Ui/src/settings/pausing/pauseCopy.ts";
import { SETTINGS_PAGE_PATH } from "../../lib/contract.mjs";
import { answerRoute } from "../../lib/scripted-routes.mjs";
import { seedCoveStudio, test } from "../../lib/whisparr-sync-fixtures.mjs";

/** @import { Page } from "@cove-extensions/e2e" */
/** @import { DownloadsPauseView } from "../../../src/WhisparrSync.Ui/src/wire/index.ts" */

/**
 * Opens the settings page over a Whisparr whose downloads are `first`.
 *
 * @param {Page} page
 * @param {string} baseUrl
 * @param {DownloadsPauseView} first
 */
async function openThePage(page, baseUrl, first) {
  let now = first;
  await answerRoute(page, "GET", "settings", () => STORED_SETTINGS);
  await answerRoute(page, "GET", "setup", () => ({
    ...SETUP_READY,
    downloadsPaused: now.pausedAtUtc !== null,
  }));
  await answerRoute(page, "GET", "downloads/pause", () => now);
  await answerRoute(page, "POST", "downloads/pause", () => {
    now = DOWNLOADS_PAUSED;
    return /** @type {const} */ ({ outcome: "done", pause: now });
  });
  const card = page.getByRole("region", { name: PAUSE_DOWNLOADS, exact: true });
  await visit(
    page,
    `${baseUrl}${SETTINGS_PAGE_PATH}`,
    card.getByRole("heading", { level: 4 }),
    "the settings page",
  );
  return card;
}

test("a pause is confirmed in Cove's dialog, and the focus comes back to the button that resumes", async ({
  page,
  baseUrl,
}) => {
  const card = await openThePage(page, baseUrl, DOWNLOADS_ON);
  const pause = card.getByRole("button", { name: PAUSE_DOWNLOADS, exact: true });
  const dialog = page.getByRole("dialog", { name: PAUSE_DOWNLOADS, exact: true });

  await pause.click();
  // Cove's dialog takes the key only once the focus is inside it.
  await expect(dialog.getByRole("button", { name: "Cancel", exact: true })).toBeFocused();
  await page.keyboard.press("Escape");
  await expect(dialog).toHaveCount(0);
  await expect(pause).toBeFocused();
  await expect(card.getByRole("heading", { name: DOWNLOADS_ARE_ON, exact: true })).toBeVisible();

  await pause.click();
  await dialog.getByRole("button", { name: PAUSE_DOWNLOADS, exact: true }).click();

  await expect(card.getByRole("heading", { name: /^Paused since / })).toBeVisible();
  await expect(card.getByRole("button", { name: RESUME_DOWNLOADS, exact: true })).toBeFocused();
});

test("a search on a studio during a pause says that nothing was searched, and links to the settings that resume", async ({
  page,
  baseUrl,
  api,
}) => {
  const studio = await seedCoveStudio(api, { name: `Studio ${randomUUID().slice(0, 8)}` });
  await answerRoute(page, "GET", "setup", () => ({ ...SETUP_READY, downloadsPaused: true }));
  await answerRoute(page, "GET", `entity/studio/${String(studio.id)}/monitoring`, () =>
    monitoringView({ monitored: true, scope: "allScenes" }),
  );
  const control = page.getByRole("button", { name: new RegExp(`^${WHISPARR_MONITORED}`) });
  await visit(page, `${baseUrl}/studio/${String(studio.id)}`, control, "the studio");

  await control.click();
  await page.getByRole("menuitem", { name: "Search all monitored", exact: true }).click();

  await expect(page.getByText(/^Nothing was searched, because downloads are paused\./)).toHaveText(
    "Nothing was searched, because downloads are paused. Resume them in Settings → Extensions → Whisparr Sync.",
  );
  await page.getByRole("link", { name: "Settings → Extensions → Whisparr Sync" }).click();
  await expect(page).toHaveURL(new RegExp(`${SETTINGS_PAGE_PATH}$`));
});
