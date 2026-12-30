// A feature movie with real products: Whisparr imports its file and reports it, Cove makes one video of
// it, and the pages of Cove show it as a movie.
import { randomInt, randomUUID } from "node:crypto";

import { expect } from "@cove-extensions/e2e";
import { pathsOf, videoDetail, videosIn } from "@cove-extensions/e2e/cove-api";
import { pollUntil } from "@cove-extensions/e2e/poll";
import { placeVideoUnregistered } from "@cove-extensions/e2e/seed-media";
import { visit } from "@cove-extensions/e2e/visit";

import { test } from "../../lib/connected-fixture.mjs";
import { COVE_SHARED, STASHDB_ENDPOINT, WHISPARR_ROOT } from "../../lib/contract.mjs";
import { restartWorker } from "../../lib/extension-state.mjs";
import {
  cardBadges,
  cardToggles,
  chooserPanel,
  confirmAction,
  hostDetailTabs,
  libraryStatusToggle,
  selectFirstCards,
  selectionResult,
  videoCards,
  whisparrTab,
} from "../../lib/page-steps.mjs";
import { sharedBetweenBothProducts } from "../../lib/tree-steps.mjs";
import { commandsNamed, instanceRead, sceneResource } from "../../lib/whisparr-instance.mjs";
import { seedCovePerformer, seedScene } from "../../lib/whisparr-sync-fixtures.mjs";

// Typed by hand, because the wording is asserted.
const MANAGED = "Movies are managed in Whisparr.";
const GONE = "Whisparr no longer has this movie. You can add it again in Whisparr.";
const NOT_REACHED = "Cove could not reach Whisparr";
const TRY_AGAIN = "Try again";
const OPEN_IN_WHISPARR = "Open in Whisparr";
const SKIPPED = "Monitor 2 scenes: 1 scene monitored, 1 skipped (movie).";
const SEARCH_BETTER = "Search for better files";
const NOTHING_SEARCHED =
  "Search for better files of 2 scenes: Nothing was searched. 2 skipped (1 movie, 1 in Whisparr without a file).";

const IMPORT_BUDGET_MS = 120_000;

const QUALITY = "WEBDL-1080p";

/** Has Whisparr import a file for the movie, as it does with a download. */
async function importMovie({ connected, isolatedCove }, movie) {
  const { instance } = connected;
  const qualities = await instanceRead(
    instance,
    "/api/v5/qualitydefinition",
    "list",
    Array.isArray,
  );
  const { quality } = qualities.find((definition) => definition.quality.name === QUALITY);
  // A hidden folder, which Cove's scan skips.
  const file = `/.arrived/${movie.title}.mp4`;
  await placeVideoUnregistered(isolatedCove, {
    fixtureName: "test-video-1080p.mp4",
    destPath: `${COVE_SHARED}${file}`,
  });
  await sharedBetweenBothProducts(isolatedCove.container, COVE_SHARED);
  const sent = await instance.post("/api/v5/command", {
    name: "ManualImport",
    importMode: "copy",
    files: [
      {
        path: `${WHISPARR_ROOT}${file}`,
        movieId: movie.id,
        quality: { quality, revision: { version: 1, real: 0, isRepack: false } },
        languages: [{ id: 1, name: "English" }],
      },
    ],
  });
  expect(sent.ok, sent.text).toBe(true);
}

const movieIn = (instance, id) =>
  instanceRead(instance, `/api/v5/movie/${String(id)}`, "movie", (json) => json?.id === id);

test.use({ stashdbStub: true });

test("a movie that Whisparr imported becomes one video, and its tab, its card and a selection show it as a movie", async ({
  page,
  baseUrl,
  connected,
  isolatedCove,
}) => {
  const { api, instance, remoteId: studioId, run, studio, studioName, whisparr } = connected;
  const performer = { foreignId: randomUUID(), name: `Mara Quill ${run}` };
  await seedCovePerformer(api, {
    name: performer.name,
    remoteIds: [{ endpoint: STASHDB_ENDPOINT, remoteId: performer.foreignId }],
  });
  const movie = await whisparr.seedEntity({
    kind: "movie",
    foreignId: String(randomInt(1_000_000, 9_000_000)),
    title: `Three Harbours ${run}`,
    monitored: true,
    releaseDate: "2025-12-12",
    overview: "Three towns, one coast and a year of weather.",
    website: "https://films.example/three-harbours",
    studioForeignId: studioId,
    studioTitle: studioName,
    performers: [performer],
  });
  const known = new Set((await videosIn(api)).map((video) => video.id));

  await importMovie({ connected, isolatedCove }, movie);
  const [video, ...others] = await pollUntil(
    async () => (await videosIn(api)).filter((one) => !known.has(one.id)),
    (videos) => videos.length > 0,
    { timeoutMs: IMPORT_BUDGET_MS, label: "Cove to have a video for the movie" },
  );
  expect(others).toEqual([]);
  // Whisparr's report names neither, so they come with the next read of its history. The worker reads
  // that when it starts.
  await restartWorker(api);
  const detail = await pollUntil(
    () => videoDetail(api, video.id),
    ({ studioId: linked, performers }) => linked === studio.id && performers.length > 0,
    { timeoutMs: IMPORT_BUDGET_MS, label: "Cove to have the movie's studio and performers" },
  );
  expect(detail).toMatchObject({
    title: movie.title,
    date: "2025-12-12",
    details: "Three towns, one coast and a year of weather.",
    urls: ["https://films.example/three-harbours"],
    remoteIds: [],
  });
  expect(detail.performers.map(({ name }) => name)).toEqual([performer.name]);
  const paths = pathsOf(detail);
  expect(paths).toHaveLength(1);

  // Cove gives the panel of a tab no role. This is what the extension draws in it.
  const tab = page.getByTestId("media-detail-layout-sidebar").locator("div:has(> fieldset)");
  const fact = (name) =>
    tab.getByRole("definition").filter({ hasText: new RegExp(String.raw`^${name}$`) });
  const link = tab.getByRole("link", { name: OPEN_IN_WHISPARR, exact: true });
  const openTab = async (state) => {
    await visit(page, `${baseUrl}/video/${String(video.id)}`, hostDetailTabs(page), "the video");
    await whisparrTab(page).click();
    await expect(tab.getByRole("group", { name: `Whisparr, ${state}` })).toBeVisible();
    await expect(fact("Movie")).toBeVisible();
  };

  await test.step("the tab of a monitored movie", async () => {
    await openTab("Monitored");
    await expect(fact(QUALITY)).toBeVisible();
    await expect(tab.getByText(MANAGED)).toBeVisible();
    await expect(tab.getByRole("button")).toHaveCount(0);
    const { titleSlug } = await movieIn(instance, movie.id);
    const address = new URL(await link.getAttribute("href"));
    expect(decodeURIComponent(address.pathname)).toBe(`/movie/${decodeURIComponent(titleSlug)}`);
  });

  await test.step("a selection skips the movie", async () => {
    const scene = await seedScene(api, `Three Harbours ${run} scene`, {
      whisparr,
      monitored: false,
    });
    await visit(
      page,
      `${baseUrl}/videos?q=${encodeURIComponent(`Three Harbours ${run}`)}`,
      cardToggles(page).first(),
      "the videos page",
    );
    await libraryStatusToggle(page).click();
    const badge = cardBadges(videoCards(page).filter({ hasNotText: scene.title }));
    await expect(badge).toHaveText(/^Monitored\s*Downloaded$/);

    await selectFirstCards(page, 2, "the videos page", { onlyCards: true });
    await page.getByRole("button", { name: "Whisparr", exact: true }).click();
    await chooserPanel(page, 2).getByRole("menuitem", { name: "Monitor", exact: true }).click();
    await confirmAction(page, "Monitor");
    await expect(selectionResult(page, SKIPPED)).toBeVisible();
    expect((await sceneResource(instance, scene.remoteId)).monitored).toBe(true);

    await page.getByRole("button", { name: "Whisparr", exact: true }).click();
    await chooserPanel(page, 2).getByRole("menuitem", { name: SEARCH_BETTER, exact: true }).click();
    await confirmAction(page, SEARCH_BETTER);
    await expect(selectionResult(page, NOTHING_SEARCHED)).toBeVisible();
    expect(await commandsNamed(instance, "MoviesSearch")).toEqual([]);
  });

  await test.step("the tab of an unmonitored movie", async () => {
    const changed = await instance.put("/api/v5/movie/editor", {
      movieIds: [movie.id],
      monitored: false,
    });
    expect(changed.ok, changed.text).toBe(true);
    await openTab("Unmonitored");
    await expect(tab.getByText(MANAGED)).toBeVisible();
    await expect(link).toBeVisible();
  });

  await test.step("Whisparr stops, and comes back", async () => {
    await whisparr.stopApp();
    await openTab("Unknown");
    await expect(tab.getByRole("region", { name: NOT_REACHED, exact: true })).toBeVisible();
    await expect(tab.getByRole("button")).toHaveText([TRY_AGAIN]);
    await expect(tab.getByText(MANAGED)).toHaveCount(0);

    await whisparr.startApp();
    await tab.getByRole("button", { name: TRY_AGAIN, exact: true }).click();
    await expect(tab.getByRole("group", { name: "Whisparr, Unmonitored" })).toBeVisible();
  });

  await test.step("the movie is removed from Whisparr", async () => {
    const removed = await instance.delete(`/api/v5/movie/${String(movie.id)}?deleteFiles=false`);
    expect(removed.ok, removed.text).toBe(true);
    await openTab("Not added");
    await expect(tab.getByText(GONE)).toBeVisible();
    await expect(link).toHaveCount(0);
    await expect(tab.getByRole("button")).toHaveCount(0);
    expect(pathsOf(await videoDetail(api, video.id))).toEqual(paths);
  });
});
