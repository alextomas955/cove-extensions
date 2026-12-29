// @ts-check
// Every read is answered here, so no Whisparr is started.
import { randomUUID } from "node:crypto";

import { expect } from "@cove-extensions/e2e";

import { libraryStatus } from "../../../src/WhisparrSync.Ui/src/common/lib/testAnswers.ts";
import { extensionRoute } from "../../lib/contract.mjs";
import { libraryStatusToggle, openLibraryPage, videoCards } from "../../lib/page-steps.mjs";
import { answerRoute } from "../../lib/scripted-routes.mjs";
import { seedScene, test } from "../../lib/whisparr-sync-fixtures.mjs";

/** @import { Page } from "@cove-extensions/e2e" */

const SCENE_STATUS_ROUTE = extensionRoute("library/video/status");

// More than one rendered window holds. A last row of one card can mount alone, and one card alone is
// one request, so no grid column count leaves a single card in the last row.
const SEEDED_CARDS = 48;

const WINDOW_SETTLE_BUDGET_MS = 30_000;

/**
 * The Cove ids each request to `route` asked about, one entry per request.
 *
 * @param {Page} page
 * @param {string} route
 */
function watchAsked(page, route) {
  /** @type {number[][]} */
  const asked = [];
  page.on("request", (request) => {
    if (new URL(request.url()).pathname === route) asked.push(request.postDataJSON().coveIds);
  });
  return asked;
}

/**
 * Waits until the first status read was answered.
 *
 * @param {Page} page
 * @param {string} route
 */
async function showStatus(page, route) {
  const answered = page.waitForResponse((response) => new URL(response.url()).pathname === route);
  await libraryStatusToggle(page).click();
  await answered;
}

/** @param {Page} page */
const cardTitles = (page) => videoCards(page).locator(".card-title").allInnerTexts();

test("a rendered window of scene cards folds into one request", async ({ page, baseUrl, api }) => {
  await answerRoute(page, "POST", "library/video/status", () =>
    libraryStatus({ kind: "video", refusal: "instanceUnreachable" }),
  );
  const run = randomUUID().slice(0, 8);
  for (let seeded = 0; seeded < SEEDED_CARDS; seeded++) await seedScene(api, `Windowed ${run}`);

  const asked = watchAsked(page, SCENE_STATUS_ROUTE);

  // With no page size Cove renders a window of the list and moves it as the user scrolls.
  await openLibraryPage(page, baseUrl, `/videos?perPage=0&q=${run}`, videoCards(page));

  // Cove gives no signal when a window stops growing, so two equal reads stand for one.
  /** @type {string[]} */
  let firstWindow = [];
  await expect
    .poll(
      async () => {
        const read = await cardTitles(page);
        const settled = read.length === firstWindow.length;
        firstWindow = read;
        return settled;
      },
      {
        message: "the host kept mounting cards",
        timeout: WINDOW_SETTLE_BUDGET_MS,
        intervals: [250, 250, 500, 1_000],
      },
    )
    .toBe(true);
  expect(firstWindow.length, "one window held the whole list").toBeLessThan(SEEDED_CARDS);

  await showStatus(page, SCENE_STATUS_ROUTE);
  await expect(page.getByRole("region", { name: "Cove could not reach Whisparr" })).toBeVisible();
  expect(asked, "one window of cards did not fold into one request").toHaveLength(1);
  expect(asked[0], "the request did not carry every card in the window").toHaveLength(
    firstWindow.length,
  );

  const seen = new Set(firstWindow);
  await expect
    .poll(
      async () => {
        await videoCards(page).last().scrollIntoViewIfNeeded();
        for (const title of await cardTitles(page)) seen.add(title);
        return seen.size;
      },
      { message: "scrolling did not reach every card", timeout: WINDOW_SETTLE_BUDGET_MS },
    )
    .toBe(SEEDED_CARDS);

  await expect
    .poll(() => new Set(asked.flat()).size, { message: "a card was never asked about" })
    .toBe(SEEDED_CARDS);
  // The first card stays drawn until the scroll. Cove draws the last row of the first window anew
  // while it scrolls, and its cards are then rightly asked about again.
  expect(asked.slice(1).flat(), "an answered card was asked about again").not.toContain(
    asked[0][0],
  );
  expect(
    asked.filter((ids) => ids.length < 2),
    "a request carried a single card",
  ).toEqual([]);
});
