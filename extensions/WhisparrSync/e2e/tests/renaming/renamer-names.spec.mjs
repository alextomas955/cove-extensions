// Whisparr's root folder is the library folder, so a download lands in the library, and Renamer renames the
// file that Whisparr records.
import { expect } from "@cove-extensions/e2e";
import { pathsOf, videoDetail, videosIn } from "@cove-extensions/e2e/cove-api";
import { pollUntil } from "@cove-extensions/e2e/poll";

import { download, seedSiteScene, startDownloads } from "../../lib/acquire-pipeline.mjs";
import { ownFile, RENAMER_ROUTE, test } from "../../lib/connected-fixture.mjs";
import { COVE_SHARED, OTHER_DRIVE, STASHDB_ENDPOINT, WHISPARR_ROOT } from "../../lib/contract.mjs";
import { readOptions, restartWorker, storedConnection } from "../../lib/extension-state.mjs";
import { mediaUnder, openOtherDrive } from "../../lib/disk-steps.mjs";
import { expectRecorded, linkMyFiles } from "../../lib/job-steps.mjs";
import {
  entryPath,
  historyRows,
  instanceState,
  sceneResource,
} from "../../lib/whisparr-instance.mjs";

const RENAME_BUDGET_MS = 90_000;
const PASS_BUDGET_MS = 60_000;

test.use({ stashdbStub: true, renamer: "enabled" });

async function renameAutomatically(api, folderRoot = "") {
  const saved = await api.put(
    `${RENAMER_ROUTE}/data/options`,
    JSON.stringify({
      FilenameTemplate: "$title",
      AutoRenamerOnUpdate: true,
      FolderRoot: folderRoot,
    }),
  );
  expect(saved.status, `saving the Renamer's options answered ${saved.text}`).toBe(200);
}

/**
 * A pass starts from its mark, which is not past the newest import. The mark reaching a record
 * written now shows that a pass has read the import since.
 */
async function anotherHistoryPass({ api, instance, whisparr }) {
  const { historyRecords } = await instanceState(instance);
  await whisparr.seedHistory({ count: 1, eventTypes: [1], expectedTotal: historyRecords + 1 });
  const newest = Date.parse((await historyRows(instance))[0].date);
  await restartWorker(api);
  await pollUntil(
    async () => storedConnection(await readOptions(api))?.BackstopWatermarkUtc,
    (mark) => Date.parse(mark) >= newest,
    { timeoutMs: PASS_BUDGET_MS, label: "a history pass after the rename" },
  );
}

/** Whisparr writes this to its history too, which the count of a history pass has to include. */
const letsGoOfItsFile = (instance, entryId) =>
  pollUntil(
    async () =>
      (await historyRows(instance)).some(
        (row) =>
          row.movieId === entryId &&
          row.eventType === "movieFileDeleted" &&
          row.data.reason === "MissingFromDisk",
      ),
    (gone) => gone,
    { timeoutMs: PASS_BUDGET_MS, label: "Whisparr to let go of a file that it cannot see" },
  );

for (const { where, folderRoot, then } of [
  { where: "in the folder it arrived in", then: "Whisparr follows it" },
  {
    where: "on a drive that Whisparr does not see",
    folderRoot: OTHER_DRIVE,
    then: "Whisparr no longer wants its scene",
  },
]) {
  test(`a new download gets the Renamer's name ${where}, stays one file, and ${then}`, async ({
    connected,
    isolatedCove,
  }) => {
    const { api, cleanup, instance, run, whisparr } = connected;
    const cove = isolatedCove.container;
    await openOtherDrive(cove);
    await renameAutomatically(api, folderRoot);

    // The download client keeps its own file, to go on seeding.
    const libraryFiles = async () =>
      [...(await mediaUnder(cove, COVE_SHARED)), ...(await mediaUnder(cove, OTHER_DRIVE))].filter(
        (path) => !path.startsWith(`${COVE_SHARED}/.downloads/`),
      );
    const videosBefore = (await videosIn(api)).map((video) => video.id);
    const arrivals = async () =>
      (await videosIn(api)).filter((video) => !videosBefore.includes(video.id));
    const filesBefore = await libraryFiles();

    await startDownloads({ isolatedCove, whisparr, cleanup });
    const scene = await seedSiteScene(whisparr, {
      foreignId: `cove-e2e-titled-New-Scene-${run}`,
      title: `New Scene ${run}`,
      releaseDate: "2025-03-03",
    });
    await download(instance, scene.id);

    const folder = folderRoot ?? COVE_SHARED;
    const renamed = await pollUntil(
      async () => (await arrivals()).flatMap(pathsOf),
      (paths) =>
        paths.some(
          (path) => path.startsWith(`${folder}/`) && path.endsWith(`/New Scene ${run}.mp4`),
        ),
      { timeoutMs: RENAME_BUDGET_MS, label: "the download to get the Renamer's name" },
    );
    expect(renamed).toHaveLength(1);

    const seen = folderRoot === undefined;
    await expect
      .poll(async () => (await sceneResource(instance, scene.foreignId)).monitored)
      .toBe(seen);
    if (seen) {
      await expectRecorded(instance, scene.id, [renamed[0].replace(COVE_SHARED, WHISPARR_ROOT)]);
    } else {
      await letsGoOfItsFile(instance, scene.id);
    }

    await anotherHistoryPass(connected);
    expect((await arrivals()).map(pathsOf)).toEqual([renamed]);
    expect((await libraryFiles()).toSorted()).toEqual([...filesBefore, ...renamed].toSorted());
  });
}

test("an upgrade of a file of mine that the Renamer moves to another drive takes its place in the video once", async ({
  connected,
  isolatedCove,
}) => {
  const { api, cleanup, instance, run, studio, whisparr } = connected;
  const cove = isolatedCove.container;
  await openOtherDrive(cove);

  await startDownloads({ isolatedCove, whisparr, cleanup });
  const remoteId = `cove-e2e-titled-Owned-Scene-${run}`;
  const scene = await seedSiteScene(whisparr, {
    foreignId: remoteId,
    title: `Owned Scene ${run}`,
    releaseDate: "2025-02-02",
  });
  const video = await ownFile({
    api,
    isolatedCove,
    instanceContainer: whisparr.container,
    instanceMount: WHISPARR_ROOT,
    studio,
    destDir: `${WHISPARR_ROOT}/mine`,
    destName: "a name I chose 480p.mp4",
    identity: { endpoint: STASHDB_ENDPOINT, remoteId },
  });
  await linkMyFiles(api, studio, "the linking run");
  expect(await entryPath(instance, scene.id)).toBe(`${WHISPARR_ROOT}/mine`);
  // After the linking run, or Renamer has moved the file where Whisparr cannot follow.
  await renameAutomatically(api, OTHER_DRIVE);
  await download(instance, scene.id);

  const held = async () => pathsOf(await videoDetail(api, video.id));
  await pollUntil(held, (paths) => paths.length === 1 && paths[0].startsWith(`${OTHER_DRIVE}/`), {
    timeoutMs: RENAME_BUDGET_MS,
    label: "the upgrade alone, on the other drive",
  });
  await letsGoOfItsFile(instance, scene.id);

  await anotherHistoryPass(connected);
  expect(await held(), "a later history pass added the upgrade again").toHaveLength(1);
  expect(await mediaUnder(cove, OTHER_DRIVE)).toHaveLength(1);
});
