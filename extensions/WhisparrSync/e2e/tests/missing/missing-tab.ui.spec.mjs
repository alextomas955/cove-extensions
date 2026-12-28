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
  SETUP_READY,
  setupFailing,
} from "../../../src/WhisparrSync.Ui/src/common/lib/testAnswers.ts";
import {
  COULD_NOT_REACH_WHISPARR,
  nameWithReason,
  SCENE_SEARCH_IS_WITH_WHISPARR,
  SETTINGS_PATH,
  VERB_LABEL,
  WAITING_FOR_WHISPARR,
  WORKING_IN_WHISPARR,
} from "../../../src/WhisparrSync.Ui/src/common/ui/copy.ts";
import {
  ACTION_REFRESH,
  MISSING_MONITOR_ALL,
  MISSING_UNMONITOR_ALL,
  NOT_RELEASED_YET,
  THIS_STUDIO_ONLY,
  WHISPARR_NOT_REACHED_OLDER_LIST,
  anyway,
  exclusionWasRemoved,
  mayHaveScene,
  missingExcludeConfirmation,
  sceneWasExcluded,
} from "../../../src/WhisparrSync.Ui/src/missing/missingCopy.ts";
import { STASHDB_ENDPOINT } from "../../lib/contract.mjs";
import { missingCards, missingTab } from "../../lib/page-steps.mjs";
import { answerRoute } from "../../lib/scripted-routes.mjs";
import { seedCoveStudio, seedCoveVideo, test } from "../../lib/whisparr-sync-fixtures.mjs";

/** @import { ApiClient, Locator, Page } from "@cove-extensions/e2e" */
/** @import { MissingCard, MissingPageView, SetupCheckView } from "../../../src/WhisparrSync.Ui/src/wire/types.gen.ts" */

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
 * @param {SetupCheckView} setup
 */
async function openTheTabOf(page, baseUrl, studioId, query, setup = SETUP_READY) {
  await answerRoute(page, "GET", "setup", () => setup);
  await visit(
    page,
    `${baseUrl}/studio/${String(studioId)}?${query}`,
    missingTab(page),
    "the studio detail page",
  );
  await missingTab(page).click();
}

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

  // The ring and the accent border are classes Cove's stylesheet has to declare.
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

/** The line of a job that changed every scene, which the tab does not repeat. */
const RESULT = "2 scenes changed.";

/**
 * Answers the reads and the exclusion presses of a studio's tab from one list of scenes.
 *
 * @param {Page} page
 * @param {number} studioId
 * @param {readonly MissingCard[]} scenes
 */
async function answerFromScenes(page, studioId, scenes) {
  /** @type {Set<string>} */
  const excluded = new Set();
  const route = /** @type {const} */ (`entity/studio/${String(studioId)}/missing`);

  await answerRoute(page, "GET", route, (query) => {
    const showsExcluded = query.get("filters") === "status:excluded";
    const cards = scenes
      .filter(({ providerSceneId }) => excluded.has(providerSceneId) === showsExcluded)
      .map((scene) =>
        showsExcluded ? { ...scene, state: /** @type {const} */ ("excluded") } : scene,
      );
    const states = ["Monitored", "Unmonitored", ...(excluded.size > 0 ? ["Excluded"] : [])];
    return missingPage({
      cards,
      catalogueSize: cards.length,
      monitoredCount: cards.filter(({ state }) => state === "monitored").length,
      excludedCount: excluded.size,
      facets: [
        {
          key: "status",
          label: "Status",
          values: states.map((label) => ({ value: label.toLowerCase(), label })),
        },
      ],
      providerName: "StashDB",
    });
  });
  for (const { providerSceneId } of scenes) {
    await answerRoute(page, "POST", `${route}/${providerSceneId}/exclude`, () => {
      excluded.add(providerSceneId);
      return missingActionResult({ state: "excluded" });
    });
    await answerRoute(page, "POST", `${route}/${providerSceneId}/remove-exclusion`, () => {
      excluded.delete(providerSceneId);
      return missingActionResult({ state: "unmonitored" });
    });
  }

  let jobs = 0;
  return {
    /**
     * Answers the next job of the selection bar.
     *
     * @param {(excluded: Set<string>) => void} does
     */
    nextJob: async (does) => {
      jobs += 1;
      const jobId = `job-${String(jobs)}`;
      await answerRoute(page, "GET", `job-status/${jobId}`, () =>
        jobStatus("completed", { entitiesApplied: 2, summary: RESULT }),
      );
      await answerRoute(page, "POST", `${route}/bulk-monitor`, () => {
        does(excluded);
        return { jobId };
      });
    },
  };
}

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

for (const [width, height] of [
  [1280, 900],
  [390, 844],
]) {
  test(`a scene is excluded, found under the Status filter and brought back, ${String(width)} wide`, async ({
    page,
    baseUrl,
    api,
  }) => {
    await page.setViewportSize({ width, height });
    const studio = await seedCoveStudio(api, { name: `Studio ${randomUUID().slice(0, 8)}` });
    const tents = scene({ title: "Two Tents by a Road", state: "monitored", ...IN_WHISPARR });
    const lamps = scene({ title: "Lamps on a Pier" });
    const boats = scene({ title: "Boats at Low Tide", state: "unmonitored", ...IN_WHISPARR });
    const script = await answerFromScenes(page, studio.id, [tents, lamps, boats]);
    await openTheTabOf(page, baseUrl, studio.id, "");
    const cards = missingCards(page);
    /** @param {MissingCard} one */
    const cardOf = (one) => cards.filter({ hasText: one.title });
    /** @param {string} name */
    const button = (name) => page.getByRole("button", { name, exact: true });
    await expect(cards).toHaveCount(3);

    await button(`Exclude ${tents.title} in Whisparr`).click();
    const excludedLine = page
      .getByRole("status")
      .filter({ hasText: sceneWasExcluded(tents.title) });
    await expect(excludedLine).toBeVisible();
    await expect(cards).toHaveCount(2);
    await expect(page.locator(":focus")).toContainText(sceneWasExcluded(tents.title));

    for (const one of [lamps, boats]) await button(`Select ${one.title}`).click();
    await script.nextJob((excluded) => {
      for (const one of [lamps, boats]) excluded.add(one.providerSceneId);
    });
    await button(VERB_LABEL.exclude).click();
    const dialog = page.getByRole("dialog");
    for (const paragraph of missingExcludeConfirmation(2).split("\n\n")) {
      await expect(dialog).toContainText(paragraph);
    }
    await dialog.getByRole("button", { name: VERB_LABEL.exclude, exact: true }).click();
    await expect(cards).toHaveCount(0);

    await filterBy(page, "Status", "excluded");
    await expect(cards).toHaveCount(3);
    await expect(page.getByRole("button", { name: "Remove filter: Status" })).toBeVisible();
    await expect(button(ACTION_REFRESH)).toBeVisible();
    await expect(button(MISSING_MONITOR_ALL)).toHaveCount(0);
    await expect(button(MISSING_UNMONITOR_ALL)).toHaveCount(0);
    await expect(cards.getByText("Excluded", { exact: true })).toHaveCount(3);
    await expect(page.getByText(RESULT)).toHaveCount(0);
    await expect(cardOf(lamps).getByRole("link", { name: /in Whisparr$/ })).toHaveCount(0);

    await button(`Remove exclusion of ${tents.title} in Whisparr`).click();
    await expect(
      page.getByRole("status").filter({ hasText: exclusionWasRemoved(tents.title) }),
    ).toBeVisible();
    await expect(cards).toHaveCount(2);

    for (const one of [lamps, boats]) await button(`Select ${one.title}`).click();
    await script.nextJob((excluded) => excluded.clear());
    await button(VERB_LABEL.removeExclusion).click();
    await expect(cards).toHaveCount(0);

    // Excluded has gone from the menu with its last scene, and the filter in force still names it.
    await button("Clear filters").first().click();
    await expect(cards).toHaveCount(3);
  });
}

// Cove sets the width of a card, and its stylesheet has to declare what wraps and what does not.
test("on the narrowest card the actions stay on one row, and the marks of a card are drawn", async ({
  page,
  baseUrl,
  api,
}) => {
  await page.setViewportSize({ width: 1280, height: 900 });
  const studio = await seedCoveStudio(api, { name: `Studio ${randomUUID().slice(0, 8)}` });
  const percent = 45;
  const lamps = scene({ title: "Lamps on a Pier" });
  await answerFromScenes(page, studio.id, [
    scene({
      title: "Two Tents by a Road, and a Third One Farther Along the Same Road",
      state: "monitored",
      notReleasedYet: true,
      ...IN_WHISPARR,
    }),
    scene({
      title: "Boats at Low Tide",
      state: "monitored",
      download: { stage: "downloading", percent },
      ...IN_WHISPARR,
    }),
    lamps,
  ]);
  await openTheTabOf(page, baseUrl, studio.id, "");
  const cards = missingCards(page);
  await expect(cards).toHaveCount(3);
  await page.getByRole("slider").first().fill("0");
  await expect(page.getByTitle("Card size: 225px")).toBeVisible();

  for (const card of await cards.all()) {
    const actions = card.getByRole("button", { name: /Whisparr$|^Search for/ });
    const tops = await actions.evaluateAll((all) =>
      all.map((one) => one.getBoundingClientRect().top),
    );
    expect(tops).toHaveLength(3);
    expect(new Set(tops).size, `the actions stand on rows ${tops.join(", ")}`).toBe(1);
  }

  const upcoming = cards.first();
  await expect(upcoming.getByText(NOT_RELEASED_YET, { exact: true })).toBeVisible();
  const mark = upcoming.getByRole("heading").locator("svg");
  const title = upcoming.getByRole("heading").getByText(/^Two Tents/);
  const [drawnMark, drawnTitle] = [await mark.boundingBox(), await title.boundingBox()];
  expect(drawnMark?.width).toBe(12);
  expect(drawnMark?.x).toBeGreaterThanOrEqual((drawnTitle?.x ?? 0) + (drawnTitle?.width ?? 0));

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
  const message = stopped.getByText(mayHaveScene(video.title, "StashDB"), { exact: true });
  await expect(message).toBeVisible();
  const [card, text, link, goOn] = await Promise.all(
    [
      stopped,
      message,
      stopped.getByRole("link", { name: "Open the video" }),
      stopped.getByRole("button", { name: new RegExp(`^${anyway("search")}`) }),
    ].map((part) => part.boundingBox()),
  );
  expect(link?.x).toBeCloseTo(text?.x ?? 0, 0);
  expect((goOn?.x ?? 0) + (goOn?.width ?? 0)).toBeLessThanOrEqual(
    (card?.x ?? 0) + (card?.width ?? 0),
  );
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

const WHISPARR_DOWN = setupFailing({ kind: "connection", reason: "unreachable" });

test("a list that cannot be read is stated once, without Cove's own error or a count", async ({
  page,
  baseUrl,
  api,
}) => {
  const studio = await seedCoveStudio(api, { name: `Studio ${randomUUID().slice(0, 8)}` });
  const route = /** @type {const} */ (`entity/studio/${String(studio.id)}/missing`);
  const alerts = page.getByRole("alert");
  const noList = page.getByLabel("Search list", { exact: true });
  await answerRoute(page, "GET", route, (query) =>
    missingPage({
      refusal: query.has("filters") ? "whisparrExcludedScenesNotRead" : "whisparrCatalogueNotRead",
    }),
  );

  await openTheTabOf(page, baseUrl, studio.id, "", WHISPARR_DOWN);
  await expect(alerts).toHaveText([/^Cove could not reach Whisparr\./]);
  await expect(page.getByText(COULD_NOT_REACH_WHISPARR)).toHaveCount(1);
  await expect(noList).toHaveCount(0);
  await expect(page.getByRole("button", { name: ACTION_REFRESH, exact: true })).toBeVisible();

  await openTheTabOf(page, baseUrl, studio.id, "wsmFilters=status%3Aexcluded");
  await expect(alerts).toHaveText([/^Cove could not read Whisparr's exclusion list/]);
  await expect(noList).toHaveCount(0);
  await page.getByRole("button", { name: "Clear filters", exact: true }).click();
  await expect(page).toHaveURL((url) => !url.searchParams.has("wsmFilters"));
});

test("an older list stays on screen while Whisparr is down, under one line that says so", async ({
  page,
  baseUrl,
  api,
}) => {
  const studio = await seedCoveStudio(api, { name: `Studio ${randomUUID().slice(0, 8)}` });
  await answerRoute(page, "GET", `entity/studio/${String(studio.id)}/missing`, () =>
    missingPage({
      cards: [scene({ title: "Two Tents by a Road" })],
      catalogueSize: 1,
      refusal: "whisparrExclusionsNotRead",
    }),
  );

  await openTheTabOf(page, baseUrl, studio.id, "", WHISPARR_DOWN);

  await expect(missingCards(page)).toHaveCount(1);
  await expect(page.getByRole("note")).toHaveText([WHISPARR_NOT_REACHED_OLDER_LIST]);
  await expect(page.getByText(COULD_NOT_REACH_WHISPARR)).toHaveCount(1);
});

test("after a search the card shows its download by itself", async ({ page, baseUrl, api }) => {
  const studio = await seedCoveStudio(api, { name: `Studio ${randomUUID().slice(0, 8)}` });
  const route = /** @type {const} */ (`entity/studio/${String(studio.id)}/missing`);
  const tents = scene({ title: "Two Tents by a Road", state: "monitored", ...IN_WHISPARR });
  let searched = false;
  await answerRoute(page, "GET", route, () => {
    const download = searched ? { stage: /** @type {const} */ ("downloading"), percent: 45 } : null;
    return missingPage({
      cards: [{ ...tents, download }],
      catalogueSize: 1,
      monitoredCount: 1,
    });
  });
  await answerRoute(page, "POST", `${route}/${tents.providerSceneId}/search`, () =>
    missingActionResult({ searchIsWithWhisparr: true }),
  );
  await openTheTabOf(page, baseUrl, studio.id, "");
  await expect(missingCards(page)).toHaveCount(1);
  // Every listed scene is monitored.
  await expect(page.getByRole("button", { name: MISSING_UNMONITOR_ALL })).toBeVisible();
  await expect(page.getByRole("button", { name: MISSING_MONITOR_ALL, exact: true })).toHaveCount(0);

  await page.getByRole("button", { name: `Search for ${tents.title}`, exact: true }).click();
  await expect(page.getByText(SCENE_SEARCH_IS_WITH_WHISPARR, { exact: true })).toBeVisible();
  searched = true;

  await expect(missingCards(page).getByText("Downloading 45%", { exact: true })).toBeVisible({
    timeout: 30_000,
  });
});
