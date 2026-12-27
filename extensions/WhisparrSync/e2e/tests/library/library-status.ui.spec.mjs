// @ts-check
// What the library pages ask the server about their cards, and what they show when Whisparr cannot be
// reached. Every read is answered here, so no Whisparr is started.
import { randomUUID } from "node:crypto";

import { expect } from "@cove-extensions/e2e";

import {
  libraryStatus,
  setupFailing,
} from "../../../src/WhisparrSync.Ui/src/common/lib/testAnswers.ts";
import { extensionRoute, STASHDB_ENDPOINT } from "../../lib/contract.mjs";
import {
  cardBadges,
  entityCards,
  libraryStatusToggle,
  openLibraryPage,
  videoCards,
} from "../../lib/page-steps.mjs";
import { answerRoute } from "../../lib/scripted-routes.mjs";
import { seedCoveStudio, seedScene, test } from "../../lib/whisparr-sync-fixtures.mjs";

/** @import { Page } from "@cove-extensions/e2e" */

// The shipped sentences, typed by hand because their wording is asserted here.
const HIDE_STATUS = "Hide Whisparr status";
const COULD_NOT_BE_READ = "Cove could not reach Whisparr. Check that Whisparr is running.";
const COULD_NOT_BE_READ_TITLE = "Cove could not reach Whisparr";
const TRY_AGAIN = "Try again";

const STUDIO_STATUS_ROUTE = extensionRoute("library/studio/status");
const SCENE_STATUS_ROUTE = extensionRoute("library/video/status");
const SETUP_READ_AGAIN_ROUTE = extensionRoute("setup/read-again");

// More than one rendered window holds. A last row of one card can mount alone, and one card alone is
// one request, so no grid column count leaves a single card in the last row.
const SEEDED_CARDS = 48;
const SCROLL_STEPS = 8;

const WINDOW_SETTLE_BUDGET_MS = 30_000;

/** How long a second request is watched for once the first was answered. */
const REPEAT_WINDOW_MS = 1_000;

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
 * Presses the control and waits until the first status read it caused was answered.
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

test("with no answer from Whisparr, one press sends one request and the row and the control say why no card has a status", async ({
  page,
  baseUrl,
  api,
}) => {
  await answerRoute(page, "POST", "library/studio/status", () =>
    libraryStatus({ kind: "studio", refusal: "instanceUnreachable" }),
  );
  await answerRoute(page, "POST", "setup/read-again", () =>
    setupFailing({ kind: "connection", subject: null, reason: "unreachable", agreement: null }),
  );
  // Other tests share this Cove, so the page lists only the studios this name matches.
  const run = randomUUID().slice(0, 8);
  await seedCoveStudio(api, {
    name: `Linked studio ${run}`,
    remoteIds: [{ endpoint: STASHDB_ENDPOINT, remoteId: randomUUID() }],
  });
  await seedCoveStudio(api, { name: `Studio with no identifier ${run}` });

  const asked = watchAsked(page, STUDIO_STATUS_ROUTE);
  await openLibraryPage(page, baseUrl, `/studios?q=${run}`, entityCards(page));
  await expect(entityCards(page)).toHaveCount(2);

  // A class present in the host stylesheet can still be reset by a later rule there, so the
  // colour is read off the page. Polled because the control fades between its two colours.
  const colour = () => libraryStatusToggle(page).evaluate((el) => getComputedStyle(el).color);
  const off = await colour();
  await showStatus(page, STUDIO_STATUS_ROUTE);
  await expect.poll(colour, { message: "the control has the same colour on as off" }).not.toBe(off);

  await expect(libraryStatusToggle(page)).toHaveAttribute(
    "aria-label",
    `${HIDE_STATUS}. ${COULD_NOT_BE_READ}`,
  );
  await expect(cardBadges(page), "a card claims a status nothing answered").toHaveCount(0);
  await expect(
    page.getByRole("region", { name: COULD_NOT_BE_READ_TITLE }),
    "the row does not say why no card has a status",
  ).toBeVisible();

  await page.waitForTimeout(REPEAT_WINDOW_MS);
  expect(asked, "the page did not ask about its cards in one request").toHaveLength(1);
  expect(asked[0]).toHaveLength(2);

  // The server answers every card read from a held setup reading that found Whisparr
  // unreachable, so the row reads the setup again before it reads the cards.
  /** @type {string[]} */
  const sent = [];
  page.on("request", (request) => {
    const path = new URL(request.url()).pathname;
    if (path === SETUP_READ_AGAIN_ROUTE || path === STUDIO_STATUS_ROUTE) sent.push(path);
  });
  const reread = page.waitForResponse(
    (response) => new URL(response.url()).pathname === STUDIO_STATUS_ROUTE,
  );
  await page.getByRole("button", { name: TRY_AGAIN, exact: true }).click();
  await reread;

  expect(sent, "the row did not read the setup again before the cards").toEqual([
    SETUP_READ_AGAIN_ROUTE,
    STUDIO_STATUS_ROUTE,
  ]);
  await expect(
    page.getByRole("region", { name: COULD_NOT_BE_READ_TITLE }),
    "the row does not say why no card has a status after reading again",
  ).toBeVisible();
});

test("a rendered window of scene cards folds into one request", async ({ page, baseUrl, api }) => {
  await answerRoute(page, "POST", "library/video/status", () =>
    libraryStatus({ kind: "video", refusal: "instanceUnreachable" }),
  );
  const run = randomUUID().slice(0, 8);
  for (let seeded = 0; seeded < SEEDED_CARDS; seeded++) await seedScene(api, `Windowed ${run}`);

  const asked = watchAsked(page, SCENE_STATUS_ROUTE);

  // With no page size the host renders a window of the list and moves it as the reader scrolls.
  await openLibraryPage(page, baseUrl, `/videos?perPage=0&q=${run}`, videoCards(page));

  // The host gives no signal when a window stops growing, so two equal reads stand for one.
  const settledTitles = async () => {
    /** @type {string[]} */
    let held = [];
    await expect
      .poll(
        async () => {
          const read = await cardTitles(page);
          const settled = read.length === held.length;
          held = read;
          return settled;
        },
        {
          message: "the host kept mounting cards",
          timeout: WINDOW_SETTLE_BUDGET_MS,
          intervals: [250, 250, 500, 1_000],
        },
      )
      .toBe(true);
    return held;
  };

  const firstWindow = await settledTitles();
  await showStatus(page, SCENE_STATUS_ROUTE);
  await page.waitForTimeout(REPEAT_WINDOW_MS);
  expect(asked, "one window of cards did not fold into one request").toHaveLength(1);
  expect(asked[0], "the request did not carry every card in the window").toHaveLength(
    firstWindow.length,
  );

  const seen = new Set(firstWindow);
  for (let step = 0; step < SCROLL_STEPS; step++) {
    const before = seen.size;
    await videoCards(page).last().scrollIntoViewIfNeeded();
    for (const title of await settledTitles()) seen.add(title);
    if (seen.size === before) break;
  }
  expect(seen.size, "scrolling mounted no new card").toBeGreaterThan(firstWindow.length);

  await expect
    .poll(() => new Set(asked.flat()).size, { message: "a card was never asked about" })
    .toBeGreaterThanOrEqual(seen.size);
  expect(
    asked.filter((ids) => ids.length < 2),
    "a request carried a single card",
  ).toEqual([]);
});
