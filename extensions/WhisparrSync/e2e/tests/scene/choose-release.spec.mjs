// What only a real Whisparr shows about a release that the user picks: that its answer to a search by
// hand is read, that it takes the release back for the scene and gives it to its download client, and that
// it remembers the download.
import { expect } from "@cove-extensions/e2e";
import { visit } from "@cove-extensions/e2e/visit";

import { seedSiteScene, startDownloads } from "../../lib/acquire-pipeline.mjs";
import { test } from "../../lib/connected-fixture.mjs";
import { STASHDB_ENDPOINT } from "../../lib/contract.mjs";
import { hostDetailTabs, missingCards, missingTab, whisparrTab } from "../../lib/page-steps.mjs";
import { olderScenesOf, studioWithScenesId } from "../../lib/provider-stub.mjs";
import { sceneResource } from "../../lib/whisparr-instance.mjs";
import { seedCoveStudio, seedCoveVideo } from "../../lib/whisparr-sync-fixtures.mjs";

// Whisparr takes the metadata of a scene that Cove adds from here.
test.use({ stashdbStub: true });

// An indexer can take long, and Whisparr asks it several times for one scene.
const SEARCH_BUDGET_MS = 40_000;

// Whisparr reads its download client on a schedule of its own.
const DOWNLOAD_BUDGET_MS = 120_000;

// Typed by hand, because the wording is asserted.
const CHOOSE = "Choose a release";
const SENT_FROM_TAB =
  "Whisparr sent it to the download client. The Whisparr tab shows the progress.";

const FITS = "Tushy Raw - 2025-01-01 - Harbour Lantern Regatta XXX 1080p WEBDL";
const OTHER_DATE = "Tushy Raw - 2023-06-14 - Harbour Lantern Regatta XXX 720p WEBDL";
const OTHER_DATE_FILE = "Tushy.Raw.-.2023-06-14.-.Harbour.Lantern.Regatta.XXX.720p.WEBDL.mp4";
const DOES_NOT_FIT = "Another Studio - 2025-01-01 - Kitchen Table XXX 1080p WEBDL";

// A line can break at no place in it, and it is wider than a phone.
const DOTTED = "Another.Studio.2025.01.01.Kitchen.Table.With.A.Long.Name.XXX.1080p.WEBDL-EXAMPLE";

const dialogNamed = (page, name) => page.getByRole("dialog", { name, exact: true });

const releaseRow = (dialog, title) =>
  dialog.getByRole("listitem").filter({ has: dialog.page().getByRole("heading", { name: title }) });

/** The names of what Whisparr gave to its download client for one scene. */
const queuedFor = async (instance, id) =>
  (await instance.get(`/api/v5/queue/details?movieId=${String(id)}`)).json.map(
    ({ title }) => title,
  );

const holdsTheFocus = (dialog) =>
  dialog.evaluate((element) => element.contains(document.activeElement));

test("a release picked on the video page is downloaded for its scene, and no other one is", async ({
  page,
  baseUrl,
  connected,
  isolatedCove,
}) => {
  test.slow();
  const { api, cleanup, instance, run, whisparr } = connected;
  const { offers, servesContent, torrents } = await startDownloads({
    isolatedCove,
    whisparr,
    cleanup,
  });
  await servesContent(false);
  await offers([FITS, OTHER_DATE, DOES_NOT_FIT]);

  const title = "Harbour Lantern Regatta";
  const remoteId = `cove-e2e-picked-${run}`;
  const scene = await seedSiteScene(whisparr, {
    foreignId: remoteId,
    title,
    releaseDate: "2025-01-01",
  });
  const video = await seedCoveVideo(api, {
    title,
    remoteIds: [{ endpoint: STASHDB_ENDPOINT, remoteId }],
  });

  await visit(page, `${baseUrl}/video/${String(video.id)}`, hostDetailTabs(page), "the video page");
  await whisparrTab(page).click();
  const opener = page.getByRole("button", { name: CHOOSE });
  await opener.click();
  const dialog = dialogNamed(page, CHOOSE);
  await expect(dialog.getByRole("heading", { name: /^Likely match / })).toBeVisible({
    timeout: SEARCH_BUDGET_MS,
  });

  await test.step("each release says why it fits", async () => {
    await expect(dialog.getByRole("link", { name: `Open ${title} at StashDB` })).toHaveAttribute(
      "href",
      `https://stashdb.org/scenes/${remoteId}`,
    );
    const likely = releaseRow(dialog, FITS);
    await expect(likely).toContainText("Same title, studio and date");
    await expect(likely.getByRole("link", { name: /^Open at / })).toHaveAttribute(
      "href",
      /^https:\/\/tracker\.example\/torrent\/fake-/,
    );
    await expect(likely).not.toContainText("already downloaded");
    const possible = releaseRow(dialog, OTHER_DATE);
    await expect(possible).toContainText("Different date: 2023-06-14");
    await expect(possible).toContainText("Whisparr refuses this release:");
    await expect(releaseRow(dialog, DOES_NOT_FIT)).toHaveCount(0);
    await dialog.getByRole("button", { name: "Show 1 other release" }).click();
    await expect(releaseRow(dialog, DOES_NOT_FIT)).toBeVisible();
    expect(await torrents()).toEqual([]);
  });

  await test.step("the keyboard stays in the dialog, and Escape closes one layer at a time", async () => {
    for (let press = 0; press < 12; press++) {
      await page.keyboard.press("Tab");
      expect(await holdsTheFocus(dialog)).toBe(true);
    }
    const download = releaseRow(dialog, FITS).getByRole("button", { name: /^Download/ });
    await download.click();
    const question = dialogNamed(page, "Download this release");
    await expect(question.getByRole("button", { name: "Cancel" })).toBeFocused();
    await page.keyboard.press("Escape");
    await expect(question).toHaveCount(0);
    await expect(dialog).toBeVisible();
    await expect(download).toBeFocused();
    await page.keyboard.press("Escape");
    await expect(dialog).toHaveCount(0);
    await expect(opener).toBeFocused();
    expect(await torrents()).toEqual([]);
  });

  await opener.click();
  await releaseRow(dialog, OTHER_DATE)
    .getByRole("button", { name: /^Download/ })
    .click();
  const question = dialogNamed(page, "Download this release");
  await expect(question).toContainText(OTHER_DATE);
  await question.getByRole("button", { name: "Download", exact: true }).click();
  await expect(dialog.getByText(SENT_FROM_TAB)).toBeVisible();
  await expect.poll(torrents, { timeout: DOWNLOAD_BUDGET_MS }).toHaveLength(1);
  await expect
    .poll(() => queuedFor(instance, scene.id), { timeout: DOWNLOAD_BUDGET_MS })
    .toEqual([OTHER_DATE_FILE]);

  await page.keyboard.press("Escape");
  const remove = page.getByRole("button", { name: "Remove download", exact: true });
  await expect(remove).toBeVisible({ timeout: DOWNLOAD_BUDGET_MS });

  await test.step("a search after the download was removed warns about that release only", async () => {
    await remove.click();
    await dialogNamed(page, "Remove download")
      .getByRole("button", { name: "Remove download", exact: true })
      .click();
    await opener.click({ timeout: DOWNLOAD_BUDGET_MS });
    await dialog.getByRole("button", { name: "Search again", exact: true }).first().click();
    await expect(releaseRow(dialog, OTHER_DATE)).toContainText(
      "Whisparr already downloaded this on",
      {
        timeout: SEARCH_BUDGET_MS,
      },
    );
    await expect(releaseRow(dialog, FITS)).not.toContainText("already downloaded");
  });
});

test("on a phone, a missing scene that left Whisparr is added and searched, and nothing fits it", async ({
  page,
  baseUrl,
  connected,
  isolatedCove,
}) => {
  test.slow();
  const { api, cleanup, instance, run, whisparr } = connected;
  // The metadata source gives Whisparr this studio again with the scene that Cove adds. Whisparr asks no
  // indexer for a scene without a studio. It keeps the names of its studios once it has read them, so
  // this one comes first.
  const studioId = studioWithScenesId(run);
  const studioName = `Studio ${studioId}`;
  await whisparr.seedEntity({ kind: "studio", foreignId: studioId, title: studioName });
  const { offers, servesContent, torrents } = await startDownloads({
    isolatedCove,
    whisparr,
    cleanup,
  });
  await servesContent(false);
  await offers([DOTTED]);

  const [remoteId] = olderScenesOf(studioId);
  const title = "Attic Lantern Regatta";
  const scene = await whisparr.seedEntity({
    kind: "scene",
    foreignId: remoteId,
    title,
    studioForeignId: studioId,
    studioTitle: studioName,
    releaseDate: "2020-01-01",
  });
  const studio = await seedCoveStudio(api, {
    name: "Northwind Films",
    remoteIds: [{ endpoint: STASHDB_ENDPOINT, remoteId: studioId }],
  });

  await page.setViewportSize({ width: 390, height: 844 });
  await visit(page, `${baseUrl}/studio/${String(studio.id)}`, missingTab(page), "the studio page");
  await missingTab(page).click();
  const opener = missingCards(page).getByRole("button", { name: `${CHOOSE} for ${title}` });
  await expect(opener).toBeVisible();
  expect((await instance.delete(`/api/v5/movie/${String(scene.id)}`)).ok).toBe(true);

  await opener.click();
  const dialog = dialogNamed(page, CHOOSE);
  await dialog
    .getByRole("button", { name: "Add and search", exact: true })
    .click({ timeout: SEARCH_BUDGET_MS });
  await expect(dialog.getByRole("heading", { name: "No match for this scene" })).toBeVisible({
    timeout: SEARCH_BUDGET_MS,
  });
  expect((await sceneResource(instance, remoteId))?.monitored).toBe(false);

  await dialog.getByRole("button", { name: "Show 1 other release" }).click();
  const download = releaseRow(dialog, DOTTED).getByRole("button", { name: /^Download/ });
  expect((await dialog.boundingBox())?.width).toBe(390);
  expect((await download.boundingBox())?.height).toBeGreaterThanOrEqual(44);
  // A link in a line of text gets its height from `reach`.
  const atTheIndexer = releaseRow(dialog, DOTTED).getByRole("link", { name: /^Open at/ });
  expect((await atTheIndexer.boundingBox())?.height).toBeGreaterThanOrEqual(44);
  // The dialog itself hides what is too wide. The part under its title scrolls.
  expect(
    await dialog.evaluate(({ lastElementChild: body }) => body.scrollWidth - body.clientWidth),
  ).toBe(0);

  await download.click();
  const question = dialogNamed(page, "Download a release that does not fit");
  await expect(question.getByRole("button", { name: "Download anyway" })).toBeVisible();
  await question.getByRole("button", { name: "Cancel" }).click();
  await expect(question).toHaveCount(0);
  expect(await torrents()).toEqual([]);
});
