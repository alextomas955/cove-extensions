// @ts-check
// The search name of a studio, inside Cove's own edit dialog. Its requests are answered here, so no
// Whisparr is started.
import { randomUUID } from "node:crypto";

import { expect } from "@cove-extensions/e2e";
import { visit } from "@cove-extensions/e2e/visit";

import {
  monitoringView,
  qualityProfiles,
  refusal,
  SETUP_READY,
} from "../../../src/WhisparrSync.Ui/src/common/lib/testAnswers.ts";
import {
  SEARCH_NAME,
  SEARCH_NAME_FIELD,
  SEARCH_NAME_REMOVE,
  SEARCH_NAME_SAVE,
  searchNameSaved,
  whisparrMonitoredName,
} from "../../../src/WhisparrSync.Ui/src/monitoring/monitoringCopy.ts";
import { answerRoute } from "../../lib/scripted-routes.mjs";
import { seedCoveStudio, test } from "../../lib/whisparr-sync-fixtures.mjs";

/** @import { ApiClient, Page } from "@cove-extensions/e2e" */

/**
 * Opens a monitored studio, answered as a Whisparr that keeps the name it is sent.
 *
 * @param {Page} page
 * @param {string} baseUrl
 * @param {ApiClient} api
 * @param {string} searchName the one the studio has
 */
async function openStudio(page, baseUrl, api, searchName) {
  const studio = await seedCoveStudio(api, {
    name: `Northwind Films ${randomUUID().slice(0, 8)}`,
  });
  let kept = searchName;
  await answerRoute(page, "GET", "setup", () => SETUP_READY);
  await answerRoute(page, "GET", "adding/quality-profiles", () => qualityProfiles());
  await answerRoute(page, "GET", `entity/studio/${String(studio.id)}/monitoring`, () =>
    monitoringView({
      monitored: true,
      scope: "futureScenes",
      searchName: kept,
      whisparrUrl: "http://whisparr.example/studio/northwind-films",
    }),
  );
  await answerRoute(
    page,
    "POST",
    `entity/studio/${String(studio.id)}/search-name`,
    (_query, body) => {
      kept = body.searchName;
      return { refusal: refusal("none") };
    },
  );
  const control = page.getByRole("button", {
    name: whisparrMonitoredName("futureScenes"),
    exact: true,
  });
  await visit(page, `${baseUrl}/studio/${String(studio.id)}`, control, "the studio");
  return control;
}

/** @param {Page} page */
function searchName(page) {
  const dialog = page.getByRole("dialog", { name: SEARCH_NAME, exact: true });
  /** @param {string} name */
  const button = (name) => dialog.getByRole("button", { name, exact: true });
  return {
    dialog,
    row: page.getByRole("menuitem", { name: SEARCH_NAME, exact: true }),
    field: dialog.getByRole("textbox", { name: SEARCH_NAME_FIELD, exact: true }),
    save: button(SEARCH_NAME_SAVE),
    remove: button(SEARCH_NAME_REMOVE),
  };
}

test("in a narrow window the menu and the dialog fit, a long name with no space wraps, and Enter saves it", async ({
  page,
  baseUrl,
  api,
}) => {
  await page.setViewportSize({ width: 390, height: 844 });
  const longName = "NorthwindShorts".repeat(8);
  const control = await openStudio(page, baseUrl, api, longName);
  const { dialog, row, field, save, remove } = searchName(page);
  const fitsInWidth = () =>
    page.evaluate(() =>
      [...document.querySelectorAll('[role="menu"], [role="dialog"], [role="status"]')].every(
        (element) =>
          element.scrollWidth <= element.clientWidth &&
          element.getBoundingClientRect().right <= window.innerWidth,
      ),
    );

  await control.click();
  await expect(row).toBeVisible();
  expect(await fitsInWidth(), "the menu is wider than its place").toBe(true);
  await row.click();

  await expect(dialog).toBeInViewport({ ratio: 1 });
  for (const button of [save, remove]) await expect(button).toBeInViewport({ ratio: 1 });
  expect(await dialog.evaluate((element) => element.clientWidth)).toBe(390);
  expect(await fitsInWidth(), "the dialog is wider than the window").toBe(true);

  await expect(field).toBeFocused();
  await field.fill(`${longName}2`);
  await page.keyboard.press("Enter");
  await expect(page.getByText(searchNameSaved(`${longName}2`))).toBeVisible();
  await expect(control).toBeFocused();
  expect(await fitsInWidth(), "the result is wider than its place").toBe(true);
});
