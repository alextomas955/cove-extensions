// Whether a file can get better is Whisparr's own judgement, so a real one gives it here for each profile
// that a scene can have.
import { expect } from "@cove-extensions/e2e";
import { visit } from "@cove-extensions/e2e/visit";

import { download, seedSiteScene, startDownloads } from "../../lib/acquire-pipeline.mjs";
import { test } from "../../lib/connected-fixture.mjs";
import { extensionRoute, STASHDB_ENDPOINT } from "../../lib/contract.mjs";
import { followJob } from "../../lib/job-steps.mjs";
import { chooserPanel, confirmAction, selectionResult, videoCards } from "../../lib/page-steps.mjs";
import { commandsNamed, sceneResource } from "../../lib/whisparr-instance.mjs";
import { seedCoveVideo } from "../../lib/whisparr-sync-fixtures.mjs";

test.use({ stashdbStub: true });

async function changeProfile(instance, id, change) {
  const route = `/api/v5/qualityprofile/${String(id)}`;
  const held = (await instance.get(route)).json;
  const saved = await instance.put(route, { ...held, ...change(held) });
  expect(saved.ok, saved.text).toBe(true);
}

/** The id a profile stops at: of a group where the quality is in one. */
const stopsAt = (item) => item.id ?? item.quality.id;

const holds = (item, qualityId) =>
  item.quality?.id === qualityId || item.items.some((one) => one.quality.id === qualityId);

// Typed by hand, because the wording is asserted.
const SEARCH_BETTER = "Search for better files";
const RESULT = "Search for a better file for 1 scene:";

test("only a file below the quality its profile stops at is searched for, and the scene stays unmonitored", async ({
  page,
  baseUrl,
  connected,
  isolatedCove,
}) => {
  test.slow();
  const { api, cleanup, instance, run, whisparr } = connected;
  await startDownloads({ isolatedCove, whisparr, cleanup });
  const remoteId = `cove-e2e-better-${run}`;
  const { id } = await seedSiteScene(whisparr, {
    foreignId: remoteId,
    title: "better",
    releaseDate: "2025-01-01",
  });
  await download(instance, id);
  const video = await seedCoveVideo(api, {
    title: "better",
    remoteIds: [{ endpoint: STASHDB_ENDPOINT, remoteId }],
  });
  const unmonitored = await api.post(extensionRoute(`scene/${String(video.id)}/unmonitor`));
  expect(unmonitored.status, unmonitored.text).toBe(200);
  const scene = await sceneResource(instance, remoteId);

  // The file that Whisparr downloaded is a video of its own in this library.
  const card = videoCards(page).filter({
    has: page.getByRole("link", { name: "Open video better", exact: true }),
  });
  await visit(page, `${baseUrl}/videos`, card, "the videos page");
  await card.getByRole("button", { name: "Select item", exact: true }).click();
  const search = async () => {
    await page.getByRole("button", { name: "Whisparr", exact: true }).click();
    const started = page.waitForResponse((response) => response.url().endsWith("/scenes/batch"));
    await chooserPanel(page, 1).getByRole("menuitem", { name: SEARCH_BETTER, exact: true }).click();
    await confirmAction(page, SEARCH_BETTER);
    const { jobId } = await (await started).json();
    await followJob(api, jobId, "the search for better files");
  };
  const searches = async () => (await commandsNamed(instance, "MoviesSearch")).length;

  await changeProfile(instance, scene.qualityProfileId, () => ({ upgradeAllowed: false }));
  await search();
  await expect(
    selectionResult(
      page,
      `${RESULT} Nothing was searched. 1 scene skipped (a quality profile that allows no upgrades).`,
    ),
  ).toBeVisible();

  const has = scene.movieFile.quality.quality.id;
  await changeProfile(instance, scene.qualityProfileId, ({ items }) => ({
    upgradeAllowed: true,
    cutoff: stopsAt(items.find((item) => holds(item, has))),
  }));
  await search();
  await expect(
    selectionResult(page, `${RESULT} Nothing was searched. 1 scene already at the wanted quality.`),
  ).toBeVisible();
  expect(await searches()).toBe(0);

  await changeProfile(instance, scene.qualityProfileId, ({ items }) => ({
    cutoff: stopsAt(items.filter((item) => item.allowed).at(-1)),
  }));
  await search();
  await expect(selectionResult(page, `${RESULT} Whisparr is searching for 1 scene.`)).toBeVisible();
  expect(await searches()).toBe(1);
  expect((await sceneResource(instance, remoteId)).monitored).toBe(false);
});
