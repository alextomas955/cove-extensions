// Downloads into a library where the Renamer names every file by itself. Whisparr's root folder is
// the library folder, so a first download lands in the library, where the Renamer takes the name
// Whisparr recorded, and an upgrade of a linked scene lands in the tree.
import { pollUntil } from "@cove-extensions/e2e/poll";

import { ROUTE as RENAMER_ROUTE } from "../../../../Renamer/e2e/lib/renamer-fixtures.mjs";
import { download, seedSiteScene, startDownloads } from "../../lib/acquire-pipeline.mjs";
import {
  cleanupStack,
  expect,
  ownFile,
  SPEC_BUDGET_MS,
  test,
} from "../../lib/connected-fixture.mjs";
import { STASHDB_ENDPOINT, WHISPARR_ROOT } from "../../lib/contract.mjs";
import {
  armBackstop,
  linkMyFiles,
  storedConnection,
  storedOptions,
  videoDetail,
  videosIn,
} from "../../lib/steps.mjs";
import { identityOf, libraryMediaUnder, sharedBetweenBothProducts } from "../../lib/tree-steps.mjs";
import {
  historyRows,
  instanceState,
  ownedEntryHoldsFile,
  rescan,
} from "../../lib/whisparr-sync-fixtures.mjs";

const COVE_SHARED = "/shared";

/** A tmpfs mount only Cove has, so a file that moves there is copied. */
const OTHER_DRIVE = "/data2";

const RENAME_BUDGET_MS = 90_000;
const PASS_BUDGET_MS = 60_000;

test.describe.configure({ timeout: SPEC_BUDGET_MS });

test.use({ stashdbStub: true, renamer: "enabled" });

/** Lets Cove write the other drive, which its restart leaves to root, and insists it is another. */
async function openOtherDrive(cove) {
  await sharedBetweenBothProducts(cove, OTHER_DRIVE);
  const [here, there] = [await identityOf(cove, COVE_SHARED), await identityOf(cove, OTHER_DRIVE)];
  expect(there.device, `${COVE_SHARED} and ${OTHER_DRIVE} are one filesystem`).not.toBe(
    here.device,
  );
}

/** Makes the Renamer name every updated video after its title, in `folderRoot` where one is given. */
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
 * Waits until a history pass has read the newest import again.
 *
 * A pass starts from its mark, which is that import. The mark reaching a record written now shows
 * that a pass has read the import since.
 */
async function anotherHistoryPass({ api, instance, whisparr }) {
  const { historyRecords } = await instanceState(instance);
  await whisparr.seedHistory({ count: 1, eventTypes: [1], expectedTotal: historyRecords + 1 });
  const newest = Date.parse((await historyRows(instance))[0].date);
  await pollUntil(
    async () => storedConnection(await storedOptions(api)).BackstopWatermarkUtc,
    (mark) => Date.parse(mark) >= newest,
    { timeoutMs: PASS_BUDGET_MS, label: "a history pass after the rename" },
  );
}

const pathsOf = (video) => video.files.map((file) => file.path);

for (const { where, folderRoot } of [
  { where: "in the library folder it arrived in", folderRoot: undefined },
  { where: "on another drive", folderRoot: OTHER_DRIVE },
]) {
  test(`a new download gets the Renamer's name ${where}, stays one file, and Whisparr keeps it`, async ({
    connected,
    isolatedCove,
  }) => {
    const { api, instance, run, whisparr } = connected;
    const cove = isolatedCove.container;
    await openOtherDrive(cove);
    await renameAutomatically(api, folderRoot);
    await armBackstop(api, await storedOptions(api));

    const libraryFiles = async () => [
      ...(await libraryMediaUnder(cove, COVE_SHARED)),
      ...(await libraryMediaUnder(cove, OTHER_DRIVE)),
    ];
    const videosBefore = (await videosIn(api)).map((video) => video.id);
    const arrivals = async () =>
      (await videosIn(api)).filter((video) => !videosBefore.includes(video.id));
    const filesBefore = await libraryFiles();

    const cleanup = cleanupStack();
    try {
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

      await rescan(instance, scene.id);
      expect(
        await ownedEntryHoldsFile(instance, scene.id),
        "Whisparr lost its file when the Renamer renamed it",
      ).toBe(true);

      await anotherHistoryPass(connected);
      expect((await arrivals()).map(pathsOf)).toEqual([renamed]);
      expect((await libraryFiles()).toSorted()).toEqual([...filesBefore, ...renamed].toSorted());
    } finally {
      await cleanup.unwind();
    }
  });
}

test("an upgrade of a linked scene that the Renamer moves to another drive is added to the video once", async ({
  connected,
  isolatedCove,
}) => {
  const { api, instance, run, studio, whisparr } = connected;
  const cove = isolatedCove.container;
  await openOtherDrive(cove);

  const cleanup = cleanupStack();
  try {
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
    // Whisparr takes its own name for the earlier file away, in a folder Cove made. The two run as
    // different users here.
    await sharedBetweenBothProducts(cove, COVE_SHARED);

    // After the linking run, or the Renamer has moved the file where Whisparr cannot follow.
    await renameAutomatically(api, OTHER_DRIVE);
    await armBackstop(api, await storedOptions(api));
    await download(instance, scene.id);

    const held = async () => pathsOf(await videoDetail(api, video.id));
    await pollUntil(
      held,
      (paths) => paths.length > 1 && paths.every((path) => path.startsWith(`${OTHER_DRIVE}/`)),
      { timeoutMs: RENAME_BUDGET_MS, label: "both files of the video on the other drive" },
    );

    await anotherHistoryPass(connected);
    expect(await held(), "a later history pass added the upgrade again").toHaveLength(2);
    expect(await libraryMediaUnder(cove, OTHER_DRIVE)).toHaveLength(2);
  } finally {
    await cleanup.unwind();
  }
});
