// What only real products show about a removal: that Whisparr deletes the torrent with its data, that a
// scene that changes can lose its row in the queue, and what the queue says about a file Whisparr does not
// import.
import { createApiClient, expect } from "@cove-extensions/e2e";
import { pollUntil } from "@cove-extensions/e2e/poll";
import { loginThroughUi, visit } from "@cove-extensions/e2e/visit";

import {
  grab,
  releasesOf,
  seedSiteScene,
  SITE_FOREIGN_ID,
  startDownloads,
} from "../../lib/acquire-pipeline.mjs";
import { test } from "../../lib/connected-fixture.mjs";
import { extensionRoute, STASHDB_ENDPOINT, WHISPARR_ROOT } from "../../lib/contract.mjs";
import {
  confirmAction,
  hostDetailTabs,
  missingCards,
  missingTab,
  whisparrTab,
} from "../../lib/page-steps.mjs";
import { namesIn } from "../../lib/tree-steps.mjs";
import { changeMediaManagement, sceneResource } from "../../lib/whisparr-instance.mjs";
import {
  isolatedCoveFixture,
  seedCoveStudio,
  seedCoveVideo,
} from "../../lib/whisparr-sync-fixtures.mjs";

test.use({ stashdbStub: true });

async function seedBoth({ api, run, whisparr }, name, releaseDate) {
  const remoteId = `cove-e2e-${name}-${run}`;
  const { id } = await seedSiteScene(whisparr, { foreignId: remoteId, title: name, releaseDate });
  const video = await seedCoveVideo(api, {
    title: name,
    remoteIds: [{ endpoint: STASHDB_ENDPOINT, remoteId }],
  });
  return { id, remoteId, videoId: video.id };
}

const queueOf = async (instance, id) =>
  (await instance.get(`/api/v5/queue/details?movieId=${String(id)}`)).json;

const QUEUE_BUDGET_MS = 120_000;

// Whisparr reads its download client on a schedule of its own, which is slower than this.
const queueWhere = (instance, id, holds, label) =>
  pollUntil(
    async () => {
      await instance.post("/api/v5/command", { name: "RefreshMonitoredDownloads" });
      return await queueOf(instance, id);
    },
    holds,
    { timeoutMs: QUEUE_BUDGET_MS, intervalMs: 2_000, label },
  );

async function shownFor(api, { videoId }) {
  const read = await api.get(extensionRoute(`scene/${String(videoId)}`));
  expect(read.status, read.text).toBe(200);
  return read.json.downloads;
}

async function remove(api, { videoId }) {
  const answered = await api.post(extensionRoute(`scene/${String(videoId)}/remove-download`));
  expect(answered.status, answered.text).toBe(200);
  return answered.json;
}

const isThere = (rows) => rows.length === 1;

const REMOVED = { outcome: "removed", refusal: { kind: "none" } };

const NONE_FOUND = { outcome: "noDownloadFound" };

const isMonitored = async (instance, { remoteId }) =>
  (await sceneResource(instance, remoteId))?.monitored;

test("a running download is removed with its torrent, and a finished one that Whisparr does not import is kept", async ({
  connected,
  isolatedCove,
}) => {
  test.slow();
  const { api, cleanup, instance, whisparr } = connected;
  const { servesContent, torrents } = await startDownloads({ isolatedCove, whisparr, cleanup });
  await servesContent(false);

  await test.step("a running download goes with its torrent", async () => {
    const running = await seedBoth(connected, "running", "2025-01-01");
    await grab(instance, running.id, (await releasesOf(instance, running.id))[0]);
    await queueWhere(instance, running.id, isThere, "the running download in the queue");
    expect(await shownFor(api, running)).toMatchObject([{ canBeRemoved: true }]);

    expect(await remove(api, running)).toMatchObject(REMOVED);
    expect(await isMonitored(instance, running)).toBe(false);
    expect(await torrents()).toEqual([]);
    await instance.post("/api/v5/command", { name: "RefreshMonitoredDownloads" });
    expect(await queueOf(instance, running.id)).toEqual([]);

    expect(await remove(api, running)).toMatchObject(NONE_FOUND);
  });

  await test.step("a download goes too when its row loses its scene", async () => {
    // The title of this release names no scene that Whisparr has, once its own scene is gone.
    const other = await seedBoth(connected, "gone", "2025-01-02");
    const unnamed = await seedBoth(connected, "unnamed", "2025-01-03");
    const [release] = await releasesOf(instance, other.id);
    await instance.delete(`/api/v5/movie/${String(other.id)}`);
    await grab(instance, unnamed.id, { ...release, shouldOverride: true });
    await queueWhere(instance, unnamed.id, isThere, "the download with another title in the queue");

    // The unmonitor takes the scene off the row, because Whisparr looks for the scene by the title again.
    expect(await remove(api, unnamed)).toMatchObject(REMOVED);
    expect(await torrents()).toEqual([]);
    expect(await isMonitored(instance, unnamed)).toBe(false);
  });

  await test.step("a finished download that Whisparr does not import stays with its file", async () => {
    await servesContent(true);
    await changeMediaManagement(instance, {
      minimumFreeSpaceWhenImporting: 100_000_000,
      skipFreeSpaceCheckWhenImporting: false,
    });
    const finished = await seedBoth(connected, "finished", "2025-01-04");
    await grab(instance, finished.id, (await releasesOf(instance, finished.id))[0]);
    await queueWhere(
      instance,
      finished.id,
      ([row]) => row?.trackedDownloadState === "importBlocked",
      "the import that is blocked",
    );
    expect(await shownFor(api, finished)).toMatchObject([
      { stage: "importBlocked", canBeRemoved: false },
    ]);

    expect(await remove(api, finished)).toMatchObject(NONE_FOUND);
    expect(await isMonitored(instance, finished)).toBe(false);
    expect(await torrents()).toHaveLength(1);
    expect(await namesIn(whisparr.container, `${WHISPARR_ROOT}/.downloads`)).toHaveLength(1);
  });
});

// Typed by hand, because the wording is asserted.
const REMOVE = "Remove download";
const REMOVED_LINE = "Download removed. The scene is not monitored.";
const NO_PERMISSION =
  "Nothing was changed. Your Cove account cannot remove downloads. It needs the Files delete permission.";

const removalTest = test.extend({
  isolatedCove: isolatedCoveFixture({ COVE_E2E_AUTH_ENABLED: "true" }),
});

const removeControl = (page) => page.getByRole("button", { name: REMOVE, exact: true });

removalTest(
  "only an account that may delete files removes a download, from the video and from a missing scene",
  async ({ page, connected, isolatedCove }) => {
    test.slow();
    const { api, cleanup, instance, whisparr } = connected;
    // Cove offers the permission to use this extension to a role only after a restart.
    await isolatedCove.restart();
    const { servesContent, torrents } = await startDownloads({ isolatedCove, whisparr, cleanup });
    await servesContent(false);

    const owned = await seedBoth(connected, "Harbour Lights", "2025-01-01");
    const missing = { remoteId: `cove-e2e-missing-${connected.run}`, title: "Attic Light" };
    missing.id = (
      await seedSiteScene(whisparr, {
        foreignId: missing.remoteId,
        title: missing.title,
        releaseDate: "2025-01-02",
      })
    ).id;
    const neighbour = { remoteId: `cove-e2e-neighbour-${connected.run}`, title: "Dry Dock" };
    neighbour.id = (
      await seedSiteScene(whisparr, {
        foreignId: neighbour.remoteId,
        title: neighbour.title,
        releaseDate: "2025-01-03",
      })
    ).id;
    for (const { id } of [owned, missing, neighbour]) {
      await grab(instance, id, (await releasesOf(instance, id))[0]);
      await queueWhere(instance, id, isThere, "the running download in the queue");
    }

    const roleName = "e2e-removes-downloads";
    const kept = [
      "extensions.read",
      "videos.read",
      "studios.read",
      "com.alextomas955.whisparrsync.use",
    ];
    const account = await isolatedCove.createRestrictedUser({
      username: roleName,
      roleName,
      permissions: [...kept, "files.delete"],
    });
    const videoPage = `${isolatedCove.baseUrl}/video/${String(owned.videoId)}`;
    await loginThroughUi(page, isolatedCove.baseUrl, account);
    await visit(page, videoPage, hostDetailTabs(page), "the video page");
    await whisparrTab(page).click();
    await expect(removeControl(page)).toBeVisible();

    // The page was read before the role lost the permission.
    const role = (await api.get("/api/roles")).json.find(({ name }) => name === roleName);
    const changed = await api.put(`/api/roles/${String(role.id)}`, { permissions: kept });
    expect(changed.status, changed.text).toBe(200);
    await removeControl(page).click();
    await confirmAction(page, REMOVE);
    await expect(page.getByText(NO_PERMISSION)).toBeVisible();
    await expect(removeControl(page)).toHaveCount(0);

    const restricted = createApiClient(() => isolatedCove.baseUrl, account.token);
    const refused = await restricted.post(
      extensionRoute(`scene/${String(owned.videoId)}/remove-download`),
    );
    expect(refused.status, refused.text).toBe(403);
    expect(refused.json).toEqual({ code: "FORBIDDEN", missing: ["files.delete"] });
    expect(await torrents()).toHaveLength(3);
    expect(await isMonitored(instance, owned)).toBe(true);

    await page.context().clearCookies();
    await page.evaluate(() => localStorage.clear());
    await loginThroughUi(page, isolatedCove.baseUrl);
    await visit(page, videoPage, hostDetailTabs(page), "the video page");
    await whisparrTab(page).click();
    await removeControl(page).click();
    await confirmAction(page, REMOVE);
    await expect(page.getByText(REMOVED_LINE)).toBeVisible();
    await expect(page.getByText("Unmonitored", { exact: true })).toBeVisible();
    expect(await isMonitored(instance, owned)).toBe(false);
    expect(await torrents()).toHaveLength(2);

    const studio = await seedCoveStudio(api, {
      name: "Northwind Films",
      remoteIds: [{ endpoint: STASHDB_ENDPOINT, remoteId: SITE_FOREIGN_ID }],
    });
    const studioPage = `${isolatedCove.baseUrl}/studio/${String(studio.id)}`;
    await visit(page, studioPage, missingTab(page), "the studio page");
    await missingTab(page).click();
    const card = missingCards(page).filter({ hasText: missing.title });
    await card
      .getByRole("button", { name: `Remove the download of ${missing.title}`, exact: true })
      .click();
    await confirmAction(page, REMOVE);

    await expect(card.getByText(REMOVED_LINE)).toBeVisible();
    await expect(card.getByText("Unmonitored", { exact: true })).toBeVisible();
    expect(await isMonitored(instance, missing)).toBe(false);
    expect(await isMonitored(instance, neighbour)).toBe(true);
    await pollUntil(torrents, isThere, {
      timeoutMs: 20_000,
      label: "the download client to have the download of the other scene only",
    });
    expect(await queueOf(instance, neighbour.id)).toHaveLength(1);
  },
);
