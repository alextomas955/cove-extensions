// A download that Whisparr finished and leaves to the user, with real products. Whisparr does so when it
// found the release by its own search and the name of the download does not name the scene.
import { expect } from "@cove-extensions/e2e";
import { videoPathsIn } from "@cove-extensions/e2e/cove-api";
import { pollUntil } from "@cove-extensions/e2e/poll";
import { visit } from "@cove-extensions/e2e/visit";

import { REVIEW, WAITING_HREF } from "../../../src/WhisparrSync.Ui/src/common/ui/copy.ts";
import {
  STUCK_IMPORT,
  STUCK_IMPORTED,
  STUCK_NOTHING_SENT,
  STUCK_REJECT,
  STUCK_REJECT_TITLE,
  STUCK_REJECTED,
  STUCK_TITLE,
} from "../../../src/WhisparrSync.Ui/src/settings/stuck-downloads/stuckCopy.ts";
import { WAITING_TITLE } from "../../../src/WhisparrSync.Ui/src/settings/waiting/waitingCopy.ts";
import { seedSiteScene, startDownloads } from "../../lib/acquire-pipeline.mjs";
import { test } from "../../lib/connected-fixture.mjs";
import { SETTINGS_PAGE_PATH } from "../../lib/contract.mjs";
import { sceneResource } from "../../lib/whisparr-instance.mjs";

const NAMES_NO_SCENE = "holiday-clip.mp4";

test.use({ stashdbStub: true });

/** Has Whisparr search for the scene itself, and waits until it holds the finished download back. */
async function searchUntilHeldBack(instance, sceneId) {
  const searched = await instance.post("/api/v5/command", {
    name: "MoviesSearch",
    movieIds: [sceneId],
  });
  expect(searched.ok, searched.text).toBe(true);
  await untilHeldBack(instance, 1, "Whisparr holds the download back");
}

/** Whisparr's queue keeps its rows until it reads its download program again, so each try asks for that. */
async function untilHeldBack(instance, count, label) {
  let queue;
  await pollUntil(
    async () => {
      await instance.post("/api/v5/command", { name: "RefreshMonitoredDownloads" });
      queue = (await instance.get("/api/v5/queue")).text;
      return JSON.parse(queue).records;
    },
    (records) =>
      records.filter((row) => row.trackedDownloadState === "importBlocked").length === count,
    { timeoutMs: 120_000, intervalMs: 2_000, label },
  ).catch((cause) => {
    throw new Error(`${cause.message}\nWhisparr's queue says: ${queue}`);
  });
}

async function holdOneBack({ connected, isolatedCove }) {
  const { cleanup, instance, run, whisparr } = connected;
  const downloads = await startDownloads({
    isolatedCove,
    whisparr,
    cleanup,
    torrentName: NAMES_NO_SCENE,
  });
  const foreignId = `cove-e2e-stuck-${run}`;
  const title = `Held back ${run}`;
  const { id } = await seedSiteScene(whisparr, { foreignId, title, releaseDate: "2025-01-01" });
  await searchUntilHeldBack(instance, id);
  return { downloads, foreignId, id, title };
}

test("a download that Whisparr holds back is imported from the page that the bar opens", async ({
  connected,
  isolatedCove,
  page,
  baseUrl,
}) => {
  const { api, instance } = connected;
  const { foreignId, title } = await holdOneBack({ connected, isolatedCove });
  const heldBefore = await videoPathsIn(api);

  const bar = page.getByRole("region", { name: WAITING_TITLE, exact: true });
  await visit(page, `${baseUrl}${SETTINGS_PAGE_PATH}`, bar, "the settings page");
  await expect(bar).toContainText("1 download needs a decision");
  await bar.getByRole("button", { name: REVIEW }).click();

  await expect(page.getByRole("heading", { name: STUCK_TITLE })).toBeVisible();
  expect(new URL(page.url()).pathname + new URL(page.url()).search).toBe(WAITING_HREF);
  const row = page.getByRole("listitem", { name: title });
  await expect(row).toContainText(NAMES_NO_SCENE);
  await row.getByRole("button", { name: `${STUCK_IMPORT} ${title}` }).click();
  // Whisparr runs the import as a command, behind whatever it has queued.
  await expect(row.getByText(STUCK_IMPORTED, { exact: true })).toBeVisible({ timeout: 60_000 });

  expect((await sceneResource(instance, foreignId)).hasFile).toBe(true);
  await pollUntil(
    async () => await videoPathsIn(api),
    (paths) => paths.length > heldBefore.length,
    { timeoutMs: 60_000, label: "Cove holds a video for the imported file" },
  );

  await untilHeldBack(instance, 0, "Whisparr no longer lists the download");
  // The address opens the list by itself, where Cove loads the extension after the page.
  await visit(
    page,
    `${baseUrl}${WAITING_HREF}`,
    page.getByRole("heading", { name: STUCK_TITLE }),
    "the list of downloads",
  );
  // Only up to the link, which is an element of its own.
  await expect(page.getByText(STUCK_NOTHING_SENT.split(" If you ")[0])).toBeVisible();
});

for (const { file, torrentsLeft, monitored } of [
  { file: "kept", torrentsLeft: 1, monitored: false },
  { file: "deleted", torrentsLeft: 0, monitored: true },
]) {
  test(`a rejected download is blocked in Whisparr, and its file is ${file}`, async ({
    connected,
    isolatedCove,
    page,
    baseUrl,
  }) => {
    const { instance } = connected;
    const { downloads, id, title } = await holdOneBack({ connected, isolatedCove });
    // Whisparr's queue goes on listing the scene with its old state after this route.
    const set = await instance.patch(`/api/v5/movie/bulk/monitor?monitored=${monitored}`, [id]);
    expect(set.ok).toBe(true);
    const row = page.getByRole("listitem", { name: title });
    await visit(page, `${baseUrl}${WAITING_HREF}`, row, "the list of downloads");

    await row.getByRole("button", { name: `${STUCK_REJECT} ${title}` }).click();
    const dialog = page.getByRole("dialog", { name: STUCK_REJECT_TITLE });
    await expect(dialog).toContainText(`Downloaded for: ${title}`);
    await expect(dialog).toContainText(
      monitored
        ? "It then searches for another release."
        : "The scene or movie is not monitored, so Whisparr does not search for another release.",
    );
    const deleteFile = dialog.getByRole("checkbox", { name: "Also delete file from disk" });
    await expect(deleteFile).not.toBeChecked();
    if (file === "deleted") await deleteFile.check();
    await dialog.getByRole("button", { name: STUCK_REJECT, exact: true }).click();
    await expect(row.getByText(STUCK_REJECTED, { exact: true })).toBeVisible({ timeout: 30_000 });
    await expect(row).toContainText(`File ${file}`);

    const blocked = (await instance.get("/api/v5/blocklist?pageSize=10")).json;
    expect(blocked.records.map((record) => record.movieId)).toEqual([id]);
    await untilHeldBack(instance, 0, "Whisparr no longer lists the download");
    await expect.poll(async () => (await downloads.torrents()).length).toBe(torrentsLeft);
  });
}
