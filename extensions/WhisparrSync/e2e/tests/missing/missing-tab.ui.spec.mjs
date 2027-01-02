// @ts-check
// What the Missing tab takes from the Cove page around it. Each page of scenes is
// answered here, so no Whisparr is started.
import { randomUUID } from "node:crypto";

import { expect } from "@cove-extensions/e2e";
import { visit } from "@cove-extensions/e2e/visit";

import {
  jobStatus,
  missingActionResult,
  missingCard,
  missingPage,
  PERFORMER,
  refusal,
  sceneDownload,
  setupFailing,
  SETUP_READY,
} from "../../../src/WhisparrSync.Ui/src/common/lib/testAnswers.ts";
import {
  nameWithReason,
  SETTINGS_PATH,
  SETUP_IS_BEING_CHECKED,
  VERB_LABEL,
  WAITING_FOR_WHISPARR,
  WORKING_IN_WHISPARR,
  mayHaveScene,
} from "../../../src/WhisparrSync.Ui/src/common/ui/copy.ts";
import {
  MISSING_LIST_IS_BEING_READ,
  NOT_RELEASED_YET,
  THIS_STUDIO_ONLY,
  anyway,
  exclusionWasRemoved,
  missingExcludeConfirmation,
  openInWhisparrName,
  showUnmatchedVideos,
} from "../../../src/WhisparrSync.Ui/src/missing/missingCopy.ts";
import { STASHDB_ENDPOINT } from "../../lib/contract.mjs";
import { missingCards, missingTab, sceneResult } from "../../lib/page-steps.mjs";
import { answerRoute } from "../../lib/scripted-routes.mjs";
import { seedCoveStudio, seedCoveVideo, test } from "../../lib/whisparr-sync-fixtures.mjs";

/** @import { ApiClient, Locator, Page } from "@cove-extensions/e2e" */
/** @import { MissingCard, MissingPageView } from "../../../src/WhisparrSync.Ui/src/wire/types.gen.ts" */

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

  await openTheTabOf(page, baseUrl, studio.id, `wsmPerPage=${String(pageSize)}`);
  await expect(missingCards(page)).toHaveCount(pageSize);
  return studio;
}

/**
 * @param {Page} page
 * @param {string} baseUrl
 * @param {number} studioId
 * @param {string} query
 */
async function openTheTabOf(page, baseUrl, studioId, query) {
  await answerRoute(page, "GET", "setup", () => SETUP_READY);
  await visit(
    page,
    `${baseUrl}/studio/${String(studioId)}?${query}`,
    missingTab(page),
    "the studio detail page",
  );
  await missingTab(page).click();
}

/**
 * @param {Page} page
 * @param {ReturnType<typeof jobStatus>} job
 */
const answerJob = (page, job) =>
  page.route("**/api/jobs/job-1", (route) => route.fulfill({ json: job }));

/** @param {Page} page */
const searchField = (page) => page.getByLabel("Search list", { exact: true });
/** @param {Page} page */
const sortControl = (page) => page.getByLabel("Primary sort", { exact: true });
/** @param {Page} page */
const performerInForce = (page) =>
  page.getByRole("button", { name: "Remove filter: Performer", exact: true });

/**
 * @param {Page} page
 * @param {string} facet
 * @param {string} value
 */
async function filterBy(page, facet, value) {
  await page.getByRole("button", { name: /^Filters/ }).click();
  const dialog = page.getByRole("dialog");
  await dialog.getByRole("tab", { name: facet, exact: true }).click();
  await dialog.getByRole("combobox").selectOption(value);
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
  await filterBy(page, PERFORMER.label, PERFORMER.values[0].value);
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

test("Cove's list shortcuts, its range selection and its pager act on the tab's scenes", async ({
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

test("the controls of the tab show the keyboard focus", async ({ page, baseUrl, api }) => {
  await openTheTab(page, baseUrl, api);
  const card = missingCards(page).first();
  await card.getByRole("button", { name: "Select scene" }).click();

  // The ring and the accent border are classes Cove's stylesheet has to declare.
  /** @param {string} name */
  const button = (name) => page.getByRole("button", { name, exact: true });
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
});

for (const [width, height] of [
  [1280, 720],
  [390, 844],
]) {
  test(`reading the list and the setup moves nothing in the toolbar, ${String(width)} wide`, async ({
    page,
    baseUrl,
    api,
  }) => {
    await page.setViewportSize({ width, height });
    const studio = await seedCoveStudio(api, { name: `Studio ${randomUUID().slice(0, 8)}` });
    /** @type {PromiseWithResolvers<MissingPageView>} */
    const list = Promise.withResolvers();
    /** @type {PromiseWithResolvers<typeof SETUP_READY>} */
    const setup = Promise.withResolvers();
    await answerRoute(
      page,
      "GET",
      `entity/studio/${String(studio.id)}/missing`,
      () => list.promise,
    );
    await answerRoute(page, "GET", "setup", () => setup.promise);
    await visit(
      page,
      `${baseUrl}/studio/${String(studio.id)}`,
      missingTab(page),
      "the studio detail page",
    );
    await missingTab(page).click();

    const toolbar = page
      .locator("div.rounded-xl")
      .filter({ has: searchField(page) })
      .last();
    const box = () =>
      toolbar.evaluate((element) => {
        const { left, top, width, height } = element.getBoundingClientRect();
        return { left, top, width, height };
      });
    /** @param {string} reason */
    const heldRefresh = (reason) =>
      page.getByRole("button", { name: nameWithReason("Refresh", reason), exact: true });
    const notice = page.getByRole("note");

    await expect(heldRefresh(MISSING_LIST_IS_BEING_READ)).toBeVisible();
    await expect(notice).toHaveCount(0);
    const before = await box();

    list.resolve(
      missingPage({
        cards: [scene({ title: "Two Tents by a Road" })],
        catalogueSize: 1,
        facets: [PERFORMER],
      }),
    );
    await expect(missingCards(page)).toHaveCount(1);
    await expect(heldRefresh(SETUP_IS_BEING_CHECKED)).toBeVisible();
    await expect(notice).toHaveCount(0);
    expect(await box()).toEqual(before);

    setup.resolve(setupFailing({ kind: "connection", reason: "unreachable" }));
    await expect(notice).toBeVisible();
    const noticeLeft = await notice.evaluate((element) => element.getBoundingClientRect().left);
    expect(noticeLeft).toBe(before.left);
  });
}

test("the Filters button stays when the list turns out to be empty", async ({
  page,
  baseUrl,
  api,
}) => {
  const studio = await seedCoveStudio(api, { name: `Studio ${randomUUID().slice(0, 8)}` });
  /** @type {PromiseWithResolvers<MissingPageView>} */
  const list = Promise.withResolvers();
  await answerRoute(page, "GET", `entity/studio/${String(studio.id)}/missing`, () => list.promise);
  await openTheTabOf(page, baseUrl, studio.id, "");
  const filters = page.getByRole("button", { name: /^Filters/ });
  await filters.click();
  const dialog = page.getByRole("dialog");
  await expect(dialog.getByRole("tab", { name: "Year", exact: true })).toBeVisible();

  list.resolve(missingPage());
  await expect(page.getByRole("button", { name: "Refresh", exact: true })).toBeAttached();
  await expect(dialog).toBeVisible();
  await page.keyboard.press("Escape");
  await expect(filters).toBeVisible();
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
    await answerJob(page, jobStatus("failed", { summary }));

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
  await answerJob(page, jobStatus("running"));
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

  await page.getByRole("link", { name: showUnmatchedVideos(1), exact: true }).click();

  await expect(page.getByText("Unmatched video", { exact: true }).first()).toBeVisible();
  await expect(page.getByText("Matched video", { exact: true })).toHaveCount(0);
  await expect(missingTab(page)).toHaveAttribute("aria-selected", "false");
});

// The underline is a class Cove's stylesheet has to declare. With no Whisparr connected the tab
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

/** @param {Partial<MissingCard>} overrides */
const scene = (overrides) =>
  missingCard({
    providerSceneId: randomUUID(),
    sceneUrl: "https://source.invalid/scene",
    releaseDate: "2019-04-02",
    studioName: "Lantern Field Studio",
    ...overrides,
  });

const IN_WHISPARR = { whisparrUrl: "http://whisparr.invalid/movie/1" };

// Cove pins the selection bar at the bottom of a narrow window, and its dialogs take the width there is.
test("in a narrow window a scene is excluded from the selection bar and brought back from its card", async ({
  page,
  baseUrl,
  api,
}) => {
  await page.setViewportSize({ width: 390, height: 844 });
  const studio = await seedCoveStudio(api, { name: `Studio ${randomUUID().slice(0, 8)}` });
  const route = /** @type {const} */ (`entity/studio/${String(studio.id)}/missing`);
  const tents = scene({ title: "Two Tents by a Road", ...IN_WHISPARR });
  const facets = [
    { key: "status", label: "Status", values: [{ value: "excluded", label: "Excluded" }] },
  ];
  let answer = missingPage({ cards: [tents], catalogueSize: 1, facets });
  await answerRoute(page, "GET", route, () => answer);
  await answerRoute(page, "POST", `${route}/bulk-monitor`, () => ({ jobId: "job-1" }));
  await answerJob(page, jobStatus("completed", { unitsSucceeded: 1 }));
  await answerRoute(page, "POST", `${route}/${tents.providerSceneId}/remove-exclusion`, () =>
    missingActionResult({ state: "unmonitored" }),
  );
  await openTheTabOf(page, baseUrl, studio.id, "");
  /** @param {string} name */
  const button = (name) => page.getByRole("button", { name, exact: true });
  const cards = missingCards(page);

  await button(`Select ${tents.title}`).click();
  await button(VERB_LABEL.exclude).click();
  const dialog = page.getByRole("dialog");
  for (const paragraph of missingExcludeConfirmation(1).split("\n\n")) {
    await expect(dialog.getByText(paragraph)).toBeInViewport({ ratio: 1 });
  }
  answer = missingPage({ excludedCount: 1, facets });
  await dialog.getByRole("button", { name: VERB_LABEL.exclude, exact: true }).click();
  await expect(cards).toHaveCount(0);

  answer = missingPage({
    cards: [{ ...tents, state: "excluded" }],
    catalogueSize: 1,
    excludedCount: 1,
    facets,
  });
  await filterBy(page, "Status", "excluded");
  await expect(cards.getByText("Excluded", { exact: true })).toBeVisible();

  answer = missingPage();
  await button(`Remove exclusion of ${tents.title} in Whisparr`).click();
  await expect(sceneResult(page, tents.title, exclusionWasRemoved(tents.title))).toBeInViewport({
    ratio: 1,
  });
});

// Cove sets the width of a card, and its stylesheet has to declare what wraps and what does not.
test("on the narrowest card the actions stay on one row in line with the other cards, and no action is cut off", async ({
  page,
  baseUrl,
  api,
}) => {
  await page.setViewportSize({ width: 1280, height: 900 });
  const studio = await seedCoveStudio(api, { name: `Studio ${randomUUID().slice(0, 8)}` });
  const percent = 45;
  const lamps = scene({ title: "Lamps on a Pier" });
  const listed = missingPage({
    cards: [
      scene({
        title: "Two Tents by a Road, and a Third One Farther Along the Same Road",
        state: "monitored",
        notReleasedYet: true,
        ...IN_WHISPARR,
      }),
      // Its pill is the widest one, so its actions are the first to wrap.
      scene({
        title: "Boats at Low Tide",
        state: "monitored",
        downloads: [
          {
            stage: "downloading",
            percent,
            reason: null,
            canBeRemoved: false,
            needsADecision: false,
          },
        ],
        ...IN_WHISPARR,
      }),
      lamps,
    ],
    catalogueSize: 3,
    monitoredCount: 2,
    providerName: "StashDB",
  });
  await answerRoute(page, "GET", `entity/studio/${String(studio.id)}/missing`, () => listed);
  await openTheTabOf(page, baseUrl, studio.id, "");
  const cards = missingCards(page);
  await expect(cards).toHaveCount(3);
  await page.getByRole("slider").first().fill("0");
  await expect(page.getByTitle("Card size: 225px")).toBeVisible();

  for (const { title, whisparrUrl } of listed.cards) {
    const card = cards.filter({ hasText: title });
    const actions = card
      .getByRole("button", { name: /Whisparr$|^Search for/ })
      .or(card.getByRole("link", { name: openInWhisparrName(title), exact: true }));
    await expect(actions).toHaveCount(whisparrUrl === null ? 3 : 4);
    const tops = await actions.evaluateAll((all) =>
      all.map((one) => one.getBoundingClientRect().top),
    );
    expect(new Set(tops).size, `the actions stand on rows ${tops.join(", ")}`).toBe(1);
  }

  await expect(cards.first().getByText(NOT_RELEASED_YET, { exact: true })).toBeVisible();

  const video = { videoId: 41, title: "Boats and Lamps Seen From the Old Pier at Night" };
  await answerRoute(
    page,
    "POST",
    `entity/studio/${String(studio.id)}/missing/${lamps.providerSceneId}/search`,
    () =>
      missingActionResult({
        state: "notAdded",
        refusal: refusal("libraryMayHaveScene"),
        ownedCopy: video,
      }),
  );
  const stopped = cards.last();
  await stopped.getByRole("button", { name: /^Search for/ }).click();
  const message = stopped
    .getByRole("status")
    .filter({ hasText: mayHaveScene(video.title, "StashDB") });
  await expect(message).toBeVisible();
  const goOn = stopped.getByRole("button", { name: new RegExp(`^${anyway("search")}`) });
  await expect(goOn).toBeVisible();
  const searches = cards.getByRole("button", { name: /^Search for/ });
  await expect(searches).toHaveCount(3);
  for (const search of await searches.all()) await expect(search).toBeVisible();
  const rows = await searches.evaluateAll((all) =>
    all.map((one) => one.getBoundingClientRect().top),
  );
  expect(
    new Set(rows).size,
    "a message moved the actions of its card out of line with the others",
  ).toBe(1);
  /** @param {Locator} drawn */
  const rightEdge = (drawn) => drawn.evaluate((one) => one.getBoundingClientRect().right);
  expect(await rightEdge(goOn)).toBeLessThanOrEqual(await rightEdge(stopped));
});

test("Cove's own Include sub-studio content control adds the line on what the list covers", async ({
  page,
  baseUrl,
  api,
}) => {
  const parent = await seedCoveStudio(api, { name: `Parent ${randomUUID().slice(0, 8)}` });
  await openTheTab(page, baseUrl, api, { parent });
  await openTheTabOf(page, baseUrl, parent.id, "");
  await expect(missingCards(page).first()).toBeVisible();
  await expect(page.getByText(THIS_STUDIO_ONLY, { exact: true })).toHaveCount(0);

  await page.getByText("Include sub-studio content", { exact: true }).click();

  await expect(page.getByText(THIS_STUDIO_ONLY, { exact: true })).toBeVisible();
});

test("the control that removes a download stays on the card of a narrow page", async ({
  page,
  baseUrl,
  api,
}) => {
  const studio = await seedCoveStudio(api, { name: `Studio ${randomUUID().slice(0, 8)}` });
  await answerRoute(page, "GET", `entity/studio/${String(studio.id)}/missing`, () =>
    missingPage({
      cards: [
        missingCard({
          title: "Second Breakfast",
          state: "monitored",
          whisparrUrl: "http://whisparr:6969/movie/1",
          downloads: [sceneDownload({ stage: "warning", percent: null })],
        }),
      ],
      catalogueSize: 1,
    }),
  );
  await page.setViewportSize({ width: 320, height: 700 });
  await openTheTabOf(page, baseUrl, studio.id, "");

  const card = missingCards(page);
  const badge = card.getByText("Download warning", { exact: true });
  const remove = card.getByRole("button", {
    name: "Remove the download of Second Breakfast",
    exact: true,
  });
  await expect(remove).toBeVisible();
  const [cardBox, badgeBox, removeBox] = await Promise.all(
    [card, badge, remove].map((part) =>
      part.evaluate((element) => element.getBoundingClientRect()),
    ),
  );
  expect(removeBox.left).toBeGreaterThanOrEqual(badgeBox.right);
  expect(removeBox.right).toBeLessThanOrEqual(cardBox.right);
  expect(
    Math.abs(removeBox.top + removeBox.height / 2 - (badgeBox.top + badgeBox.height / 2)),
  ).toBeLessThan(4);
});
