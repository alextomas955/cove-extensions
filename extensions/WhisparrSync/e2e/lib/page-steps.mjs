// Steps on Cove's own pages, and the locators of what this extension draws there.
import { expect } from "@cove-extensions/e2e";
import { pollUntil } from "@cove-extensions/e2e/poll";

import {
  SCOPE_FUTURE_SCENES,
  selectionPanelName,
} from "../../src/WhisparrSync.Ui/src/common/ui/copy.ts";
import {
  HIDE_WHISPARR_STATUS,
  SHOW_WHISPARR_STATUS,
} from "../../src/WhisparrSync.Ui/src/library/libraryCopy.ts";
import {
  WHISPARR_IN_WHISPARR_NOT_MONITORED,
  WHISPARR_MONITORED,
} from "../../src/WhisparrSync.Ui/src/monitoring/monitoringCopy.ts";
import { SETUP_CHECK_AGAIN } from "../../src/WhisparrSync.Ui/src/settings/settingsCopy.ts";
import { SETTINGS_PAGE_PATH } from "./contract.mjs";

const PAGE_BUDGET_MS = 30_000;
const PAGE_ATTEMPTS = 3;

/**
 * Opens `path`, re-navigating while nothing the caller named has rendered.
 *
 * The host paints its own error boundary in place of a page whose lazily-imported chunk failed to
 * fetch, on the correct URL and indefinitely. Only a fresh navigation recovers it.
 *
 * @param {object} present - a locator for something the loaded page must draw
 * @param {string} label - what the caller was opening, named in the failure
 */
export async function visit(
  page,
  baseUrl,
  path,
  present,
  label,
  { budgetMs = PAGE_BUDGET_MS } = {},
) {
  let lastFailure = null;
  for (let attempt = 1; attempt <= PAGE_ATTEMPTS; attempt++) {
    await page.goto(`${baseUrl}${path}`);
    const rendered = await present
      .waitFor({ state: "visible", timeout: budgetMs })
      .then(() => true)
      .catch((error_) => {
        lastFailure = error_;
        return false;
      });
    if (rendered) return;
  }
  throw new Error(
    `${label}: nothing rendered at ${baseUrl}${path} across ${String(PAGE_ATTEMPTS)} navigations of ${String(budgetMs)}ms each; the page is now at ${page.url()}. The last attempt failed with: ${String(lastFailure?.message ?? lastFailure)}`,
  );
}

/**
 * The control that shows or hides the status on a library page. A reason follows its name when there is
 * one, so the match is anchored at the front.
 *
 * @param {import("@cove-extensions/e2e").Page} page
 */
export const libraryStatusToggle = (page) =>
  page.getByRole("button", {
    name: new RegExp(`^(${SHOW_WHISPARR_STATUS}|${HIDE_WHISPARR_STATUS})`),
  });

/** @param {import("@cove-extensions/e2e").Page} page */
export const entityCards = (page) => page.locator(".entity-card");
/** @param {import("@cove-extensions/e2e").Page} page */
export const videoCards = (page) => page.locator(".video-card");

/**
 * The status badges drawn in `scope`. A card with no answer keeps an empty line for its badge.
 *
 * @param {import("@cove-extensions/e2e").Page | import("@cove-extensions/e2e").Locator} scope
 */
export const cardBadges = (scope) => scope.locator(".card-extension").filter({ hasText: /\S/ });

const LIBRARY_PAGE_BUDGET_MS = 60_000;

/** Opens the library page at `path`, and waits for one of `cards` and for the status control. */
export async function openLibraryPage(page, baseUrl, path, cards) {
  await visit(page, baseUrl, path, cards.first(), path);
  await expect(libraryStatusToggle(page), `${path} drew no Whisparr status control`).toBeVisible({
    timeout: LIBRARY_PAGE_BUDGET_MS,
  });
}

const SETUP_BUDGET_MS = 60_000;

/**
 * Presses Check again on the settings page and answers the fresh setup reading the browser
 * received. The page is left open on the checklist, which shows that reading.
 */
export async function checkSetupAgain(page, baseUrl) {
  const control = page.getByRole("button", { name: SETUP_CHECK_AGAIN, exact: true });
  await visit(page, baseUrl, SETTINGS_PAGE_PATH, control, "the settings page");
  await expect(control, "the setup checklist offers no Check again control").toBeEnabled({
    timeout: SETUP_BUDGET_MS,
  });

  const answered = page.waitForResponse(
    (response) =>
      new URL(response.url()).pathname.endsWith("/setup/check") &&
      response.request().method() === "POST",
    { timeout: SETUP_BUDGET_MS },
  );
  await control.click();
  const response = await answered;
  expect(response.status(), "the fresh setup check did not answer 200").toBe(200);
  return await response.json();
}

/** Cove's own primary action on either detail page. */
export const hostEditButton = (page) => page.getByRole("button", { name: "Edit", exact: true });

/** The host's own detail-tab strip, which tells a page that has rendered from one still loading. */
export const hostDetailTabs = (page) => page.getByRole("tablist").first();

/** The menu a monitored entity's control opens. */
export const monitoredMenu = (page) => page.getByRole("menu", { name: WHISPARR_MONITORED });

/**
 * Every card's own selection toggle on a list page, in DOM order. A selected card's control is
 * renamed to "Deselect item", which a plain-string "Select item" also matches.
 */
export const cardToggles = (page) => page.getByRole("button", { name: /^(Select|Deselect) item$/ });

const CARD_BUDGET_MS = 60_000;

/**
 * Selects the first `count` cards on a list page, addressing each by position, and reads the
 * selection back off the cards.
 *
 * `onlyCards` also insists the page holds exactly `count` cards, for a caller whose list holds
 * nothing but what it seeded.
 */
export async function selectFirstCards(page, count, where, { onlyCards = false } = {}) {
  const toggles = cardToggles(page);
  await expect(
    toggles.first(),
    `${where}: no selectable card rendered within ${String(CARD_BUDGET_MS)}ms, so nothing could be selected`,
  ).toBeVisible({ timeout: CARD_BUDGET_MS });
  if (onlyCards) {
    await expect(
      toggles,
      `${where}: the page does not hold the ${String(count)} cards that were seeded`,
    ).toHaveCount(count);
  }

  for (let index = 0; index < count; index++) {
    await toggles.nth(index).click();
  }

  await expect(
    page.getByRole("button", { name: "Deselect item", exact: true }),
    `${where}: the cards do not report ${String(count)} selected after ${String(count)} click(s), so the selection the caller needs never happened`,
  ).toHaveCount(count);
}

/** The panel the bulk control opens over `selected` cards, by its accessible name. */
export const chooserPanel = (page, selected) =>
  page.getByRole("menu", { name: selectionPanelName(selected), exact: true });

/** Confirms the host's confirmation dialog, whose confirm button carries the action's own label. */
export const confirmAction = (page, label) =>
  page.getByRole("dialog").getByRole("button", { name: label, exact: true }).click();

/** The Missing tab, by the label the manifest advertises it under. */
export const missingTab = (page) => page.getByRole("tab", { name: "Missing" }).first();

/**
 * The cards the Missing tab's grid drew.
 *
 * @param {import("@cove-extensions/e2e").Page} page
 */
export const missingCards = (page) =>
  page.locator("article").filter({ has: page.locator("img, h3") });

const CONTROL_BUDGET_MS = 60_000;
const GESTURE_BUDGET_MS = 60_000;

/**
 * The scene tab on Cove's video page, by the label the manifest advertises it under.
 *
 * @param {import("@cove-extensions/e2e").Page} page
 */
export const whisparrTab = (page) =>
  page.getByRole("tab", { name: "Whisparr", exact: true }).first();

/** Monitors the seeded studio from its own page, and waits for the instance's row to say so. */
export async function monitorStudio(page, baseUrl, studio, studioMonitored) {
  const control = page
    .getByRole("button", { name: new RegExp(`^${WHISPARR_IN_WHISPARR_NOT_MONITORED}`) })
    .first();
  await visit(page, baseUrl, `/studio/${String(studio.id)}`, control, "the studio detail page");
  await expect(
    control,
    `the control does not report the seeded studio as unmonitored within ${String(CONTROL_BUDGET_MS)}ms, so the read did not reach the instance`,
  ).toBeVisible({ timeout: CONTROL_BUDGET_MS });
  await control.click();

  const menu = page.getByRole("menu", { name: WHISPARR_IN_WHISPARR_NOT_MONITORED });
  await expect(menu, "the control opened no menu").toBeVisible({ timeout: CONTROL_BUDGET_MS });
  await menu.getByRole("menuitem", { name: SCOPE_FUTURE_SCENES, exact: true }).click();
  await confirmAction(page, SCOPE_FUTURE_SCENES);
  await pollUntil(studioMonitored, (monitored) => monitored === true, {
    timeoutMs: GESTURE_BUDGET_MS,
    label: "the instance's own row after the monitor gesture",
  });
  // The confirmation closed the menu, so it is opened again on the control as it now reads.
  const monitored = page
    .getByRole("button", { name: new RegExp(`^${WHISPARR_MONITORED}`) })
    .first();
  await expect(
    monitored,
    "the control does not report the studio as monitored, so the rows a monitored entity offers are out of reach",
  ).toBeVisible({ timeout: GESTURE_BUDGET_MS });
  await monitored.click();
  await expect(monitoredMenu(page), "the monitored control opened no menu").toBeVisible();
}
