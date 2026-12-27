// @ts-check
// What the Missing tab takes from the Cove page around it: the address, the list shortcuts, the
// range selection, the page sizes, the pager and the stylesheet that paints focus and links. Each page of scenes is
// answered here, so no Whisparr is started.
import { randomUUID } from "node:crypto";

import { expect } from "@cove-extensions/e2e";
import { visit } from "@cove-extensions/e2e/visit";

import {
  jobStatus,
  missingCard,
  missingPage,
  PERFORMER,
  SETUP_READY,
} from "../../../src/WhisparrSync.Ui/src/common/lib/testAnswers.ts";
import {
  nameWithReason,
  SETTINGS_PATH,
  VERB_LABEL,
  WAITING_FOR_WHISPARR,
  WORKING_IN_WHISPARR,
} from "../../../src/WhisparrSync.Ui/src/common/ui/copy.ts";
import { STASHDB_ENDPOINT } from "../../lib/contract.mjs";
import { missingCards, missingTab } from "../../lib/page-steps.mjs";
import { answerRoute } from "../../lib/scripted-routes.mjs";
import { seedCoveStudio, seedCoveVideo, test } from "../../lib/whisparr-sync-fixtures.mjs";

/** @import { ApiClient, Locator, Page } from "@cove-extensions/e2e" */
/** @import { MissingPageView } from "../../../src/WhisparrSync.Ui/src/wire/types.gen.ts" */

const SEARCH = "sunrise";
const SORT = "title";
// The tab is opened at this page size unless a test says otherwise, so two pages need few scenes.
const SCENES_ON_A_PAGE = 4;
// The most scenes the server puts on a page.
const LARGEST_PAGE = 100;

/**
 * Answers the tab's own reads with `sceneCount` scenes, a page at a time, under a setup that passes.
 *
 * @param {Page} page
 * @param {string} baseUrl
 * @param {ApiClient} api
 * @param {{pageSize?: number, sceneCount?: number, unmatchedVideos?: MissingPageView["unmatchedVideos"], parent?: {id: number} | null}} [listed]
 *   `parent` is a studio this one is part of, whose tab lists the same scenes
 * @returns {Promise<{id: number, name: string}>} the studio the tab is open on
 */
async function openTheTab(
  page,
  baseUrl,
  api,
  {
    pageSize = SCENES_ON_A_PAGE,
    sceneCount = pageSize * 2,
    unmatchedVideos = null,
    parent = null,
  } = {},
) {
  const studio = await seedCoveStudio(api, {
    name: `Studio ${randomUUID().slice(0, 8)}`,
    parentId: parent?.id,
  });
  const scenes = Array.from({ length: sceneCount }, (_, index) =>
    missingCard({
      providerSceneId: randomUUID(),
      title: `Scene ${String(index)}`,
      sceneUrl: "https://source.invalid/scene",
      releaseDate: "2019-04-02",
      studioName: studio.name,
    }),
  );

  await answerRoute(page, "GET", "setup", () => SETUP_READY);
  for (const { id } of parent === null ? [studio] : [studio, parent]) {
    await answerRoute(page, "GET", `entity/studio/${String(id)}/missing`, (query) => {
      const size = Number(query.get("perPage"));
      const from = (Number(query.get("page")) - 1) * size;
      return missingPage({
        cards: scenes.slice(from, from + size),
        catalogueSize: scenes.length,
        facets: [PERFORMER],
        unmatchedVideos,
      });
    });
  }

  await visit(
    page,
    `${baseUrl}/studio/${String(studio.id)}?wsmPerPage=${String(pageSize)}`,
    missingTab(page),
    "the studio detail page",
  );
  await missingTab(page).click();
  await expect(missingCards(page)).toHaveCount(pageSize);
  return studio;
}

/** @param {Page} page */
const searchField = (page) => page.getByLabel("Search list", { exact: true });
/** @param {Page} page */
const sortControl = (page) => page.getByLabel("Primary sort", { exact: true });
/** @param {Page} page */
const performerInForce = (page) =>
  page.getByRole("button", { name: "Remove filter: Performer", exact: true });

/** @param {Page} page */
async function filterByPerformer(page) {
  await page.getByRole("button", { name: "Filters", exact: true }).click();
  const dialog = page.getByRole("dialog");
  await dialog.getByRole("tab", { name: "Performer", exact: true }).click();
  await dialog.getByRole("combobox").selectOption(PERFORMER.values[0].value);
  await dialog.getByRole("button", { name: "Apply", exact: true }).click();
}

/** @param {Page} page */
async function expectTheNarrowedView(page) {
  await expect(searchField(page)).toHaveValue(SEARCH);
  await expect(sortControl(page)).toHaveValue(SORT);
  await expect(performerInForce(page)).toBeVisible();
}

test("the search, the ordering and the filter survive a reload and a change of tab", async ({
  page,
  baseUrl,
  api,
}) => {
  await openTheTab(page, baseUrl, api);

  await searchField(page).fill(SEARCH);
  await expect(page).toHaveURL((url) => url.searchParams.get("wsmQ") === SEARCH);
  await sortControl(page).selectOption(SORT);
  await filterByPerformer(page);
  await expect(page).toHaveURL((url) => url.searchParams.has("wsmFilters"));

  await page.reload();
  await missingTab(page).click();
  await expectTheNarrowedView(page);

  // Cove deletes the list keys of its own from the address on every tab change.
  await page.getByRole("tab").first().click();
  await expect(missingCards(page)).toHaveCount(0);
  await missingTab(page).click();
  await expectTheNarrowedView(page);
});

test("Cove's list shortcuts, its range selection and its pager act on the tab's scenes, and every control shows focus", async ({
  page,
  baseUrl,
  api,
}) => {
  await openTheTab(page, baseUrl, api, { sceneCount: SCENES_ON_A_PAGE * 2 + 1 });
  const cards = missingCards(page);
  /** @param {number} count */
  const selected = (count) => page.getByText(`${String(count)} selected`, { exact: true });
  const anySelected = page.getByText(/^\d+ selected$/);
  /** @type {(index: number, options?: Parameters<Locator["click"]>[0]) => Promise<void>} */
  const tick = (index, options) =>
    cards.nth(index).getByRole("button", { name: "Select scene" }).click(options);

  await page.keyboard.press("s");
  await page.keyboard.press("a");
  await expect(selected(SCENES_ON_A_PAGE)).toBeVisible();
  await page.keyboard.press("s");
  await page.keyboard.press("n");
  await expect(anySelected).toHaveCount(0);

  await tick(1);
  await tick(3, { modifiers: ["Shift"] });
  await expect(selected(3)).toBeVisible();

  await page.keyboard.press("s");
  await page.keyboard.press("i");
  await expect(selected(1)).toBeVisible();

  // The ring and the accent border are classes the host stylesheet has to declare.
  /** @param {string} name */
  const button = (name) => page.getByRole("button", { name, exact: true });
  const card = cards.first();
  const controls = [
    button("Refresh"),
    button("Monitor"),
    card.getByRole("link").first(),
    card.getByRole("button", { name: "Deselect scene" }),
    card.getByRole("button", { name: /^Monitor / }),
  ];
  for (const control of controls) {
    const drawn = () =>
      control.evaluate((element) => {
        const { boxShadow, borderColor, outlineStyle } = window.getComputedStyle(element);
        return [boxShadow, borderColor, outlineStyle].join("|");
      });
    const unfocused = await drawn();
    await control.focus();
    await expect
      .poll(drawn, { message: `${String(control)} looks the same with and without focus` })
      .not.toBe(unfocused);
  }

  const next = page.getByRole("button", { name: "Next page" }).first();
  await next.click();
  await expect(cards.filter({ hasText: "Scene 4" })).toBeVisible();
  await expect(cards).toHaveCount(SCENES_ON_A_PAGE);
  await expect(anySelected).toHaveCount(0);

  await page.getByRole("button", { name: "Last page" }).first().click();
  await expect(cards).toHaveCount(1);
  await expect(cards.filter({ hasText: "Scene 8" })).toBeVisible();
  await expect(next).toBeDisabled();
});

test("every page size the menu offers, and 100 typed under Custom, shows that many scenes", async ({
  page,
  baseUrl,
  api,
}) => {
  /** @type {number[]} */
  const asked = [];
  page.on("request", (request) => {
    const url = new URL(request.url());
    if (url.pathname.endsWith("/missing")) asked.push(Number(url.searchParams.get("perPage")));
  });
  // One of the sizes Cove always offers. Any other leaves the menu once a different one is chosen.
  await openTheTab(page, baseUrl, api, { pageSize: 40, sceneCount: LARGEST_PAGE + 1 });
  const sizes = page.getByTitle("Items per page", { exact: true });
  const offered = (await sizes.getByRole("option").allTextContents()).map((label) => label.trim());
  const numbers = offered.map(Number).filter((size) => !Number.isNaN(size));
  expect(numbers.length, `the menu offers ${offered.join(", ")}`).toBeGreaterThan(1);

  /** @param {number} size */
  const expectPageOf = async (size) => {
    await expect(missingCards(page)).toHaveCount(size);
    await expect(sizes).toHaveValue(String(size));
    expect(asked).toContain(size);
  };

  for (const size of numbers) {
    await sizes.selectOption(String(size));
    await expectPageOf(size);
  }
  await sizes.selectOption({ label: offered.find((label) => Number.isNaN(Number(label))) });
  const custom = page.getByLabel("Custom items per page", { exact: true });
  await custom.fill(String(LARGEST_PAGE));
  await custom.press("Enter");
  await expectPageOf(LARGEST_PAGE);
});

// Cove pins the selection bar under its own bar on a wide window, and at the bottom of a narrow one.
for (const [width, height] of [
  [1280, 720],
  [390, 844],
]) {
  test(`a selection whose job fails is answered in view after a scroll, ${String(width)} wide`, async ({
    page,
    baseUrl,
    api,
  }) => {
    const summary = "Nothing was changed. Whisparr is not connected.";
    await page.setViewportSize({ width, height });
    const studio = await openTheTab(page, baseUrl, api, { pageSize: 40 });
    await answerRoute(
      page,
      "POST",
      `entity/studio/${String(studio.id)}/missing/bulk-monitor`,
      () => ({ jobId: "job-1" }),
    );
    await answerRoute(page, "GET", "job-status/job-1", () => jobStatus("failed", { summary }));

    await missingCards(page).last().getByRole("button", { name: "Select scene" }).click();
    await page.getByRole("button", { name: "Monitor", exact: true }).click();
    await page.getByRole("dialog").getByRole("button", { name: "Monitor", exact: true }).click();

    await expect(page.getByText(summary, { exact: true })).toBeInViewport({ ratio: 1 });
    await expect(missingCards(page).first()).not.toBeInViewport();
  });
}

test("the tab of another studio that lists the same scenes shows no run and no tick of the first", async ({
  page,
  baseUrl,
  api,
}) => {
  const parent = await seedCoveStudio(api, { name: `Parent ${randomUUID().slice(0, 8)}` });
  const studio = await openTheTab(page, baseUrl, api, { parent });
  await answerRoute(
    page,
    "POST",
    `entity/studio/${String(studio.id)}/missing/bulk-monitor`,
    () => ({ jobId: "job-1" }),
  );
  await answerRoute(page, "GET", "job-status/job-1", () => jobStatus("running"));
  const cards = missingCards(page);
  const working = cards.getByText(WORKING_IN_WHISPARR, { exact: true });
  const ticked = page.getByRole("button", { name: "Deselect scene" });
  const monitor = page.getByRole("button", { name: VERB_LABEL.monitor, exact: true });
  const heldBack = page.getByRole("button", {
    name: nameWithReason(VERB_LABEL.monitor, WAITING_FOR_WHISPARR),
    exact: true,
  });
  /** @param {number} index */
  const tick = (index) => cards.nth(index).getByRole("button", { name: "Select scene" }).click();

  await tick(0);
  await monitor.click();
  await page.getByRole("dialog").getByRole("button", { name: "Monitor", exact: true }).click();
  await expect(working).toHaveCount(1);
  await tick(1);
  await expect(ticked).toHaveCount(2);
  await expect(heldBack).toBeVisible();

  await page.getByRole("link", { name: `Part of ${parent.name}`, exact: true }).click();
  await expect(page.getByRole("heading", { name: parent.name })).toBeVisible();
  await missingTab(page).click();
  await expect(cards).toHaveCount(SCENES_ON_A_PAGE * 2);
  await expect(working).toHaveCount(0);
  await expect(ticked).toHaveCount(0);

  // A selection here is not held back by the run of the first studio.
  await tick(2);
  await expect(monitor).toBeEnabled();
});

// The filter is one of Cove's own, read from the address. Cove shows every video for an address it
// cannot read. The second matched video stores another spelling of the source's address.
test("the videos that cannot be matched open on the studio's Videos tab, without the matched ones", async ({
  page,
  baseUrl,
  api,
}) => {
  const studio = await openTheTab(page, baseUrl, api, {
    unmatchedVideos: { count: 1, total: 3, sourceDomain: new URL(STASHDB_ENDPOINT).hostname },
  });
  for (const endpoint of [STASHDB_ENDPOINT, `${STASHDB_ENDPOINT}/`]) {
    await seedCoveVideo(api, {
      title: "Matched video",
      studioId: studio.id,
      remoteIds: [{ endpoint, remoteId: randomUUID() }],
    });
  }
  await seedCoveVideo(api, { title: "Unmatched video", studioId: studio.id });

  await page.getByRole("link", { name: "Show this video", exact: true }).click();

  await expect(page.getByText("Unmatched video", { exact: true }).first()).toBeVisible();
  await expect(page.getByText("Matched video", { exact: true })).toHaveCount(0);
  await expect(missingTab(page)).toHaveAttribute("aria-selected", "false");
});

// The underline is a class the host stylesheet has to declare. With no Whisparr connected the tab
// states where to connect one, and names that place as a link.
test("a place named inside a sentence is underlined, so it is not told from the text by colour alone", async ({
  page,
  baseUrl,
  api,
}) => {
  const studio = await seedCoveStudio(api, { name: `Studio ${randomUUID().slice(0, 8)}` });
  await visit(
    page,
    `${baseUrl}/studio/${String(studio.id)}`,
    missingTab(page),
    "the studio detail page",
  );
  await missingTab(page).click();

  const place = page.getByRole("link", { name: SETTINGS_PATH, exact: true }).first();
  await expect(place).toHaveCSS("text-decoration-line", "underline");
});
