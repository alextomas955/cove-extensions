// A library without the Renamer, where Whisparr's own renaming is on. Whisparr's root folder is the
// library folder, so a first download lands in the library itself and an upgrade of a linked scene
// lands in the tree.
import { pollUntil } from "@cove-extensions/e2e/poll";

import { download, seedSiteScene, startDownloads } from "../../lib/acquire-pipeline.mjs";
import {
  cleanupStack,
  expect,
  ownFile,
  SPEC_BUDGET_MS,
  test,
} from "../../lib/connected-fixture.mjs";
import { STASHDB_ENDPOINT, WHISPARR_ROOT } from "../../lib/contract.mjs";
import { fileRowsAfter, namingSettings } from "../../lib/reflect-owned-steps.mjs";
import { linkMyFiles, videoDetail, videosIn } from "../../lib/steps.mjs";
import {
  identityOf,
  libraryMediaUnder,
  sharedBetweenBothProducts,
  TREE_FOLDER,
} from "../../lib/tree-steps.mjs";
import { commandsNamed } from "../../lib/whisparr-sync-fixtures.mjs";

const COVE_SHARED = "/shared";
const IMPORT_BUDGET_MS = 120_000;

test.describe.configure({ timeout: SPEC_BUDGET_MS });

test.use({
  stashdbStub: true,
  whisparrNaming: {
    renameMovies: true,
    renameScenes: true,
    standardSceneFormat: "{Studio CleanTitle} {Release-Date} {Scene CleanTitle}",
  },
});

test("with Whisparr's renaming on, linking keeps the library's names, and a download and an upgrade arrive under the names Whisparr gives", async ({
  connected,
  isolatedCove,
}) => {
  const { api, instance, namingAtConnect, run, studio, whisparr } = connected;
  const cove = isolatedCove.container;

  const cleanup = cleanupStack();
  try {
    await startDownloads({ isolatedCove, whisparr, cleanup });

    const ownedId = `cove-e2e-titled-Owned-Scene-${run}`;
    const owned = await seedSiteScene(whisparr, {
      foreignId: ownedId,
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
      identity: { endpoint: STASHDB_ENDPOINT, remoteId: ownedId },
    });
    const ownPath = `${COVE_SHARED}/mine/a name I chose 480p.mp4`;
    const ownFileBefore = await identityOf(cove, ownPath);
    const libraryBefore = await libraryMediaUnder(cove, COVE_SHARED);

    await linkMyFiles(api, studio, "the first linking run");

    expect((await fileRowsAfter(instance, owned.id)).value).toEqual([
      expect.objectContaining({
        path: expect.stringContaining(`${WHISPARR_ROOT}/${TREE_FOLDER}/${ownedId}/`),
      }),
    ]);
    expect(await libraryMediaUnder(cove, COVE_SHARED)).toEqual(libraryBefore);
    const attached = await commandsNamed(instance, "ManualImport");
    expect(attached, "the first run handed Whisparr no file").toHaveLength(1);

    await linkMyFiles(api, studio, "the second linking run");
    expect(await commandsNamed(instance, "ManualImport")).toEqual(attached);

    // Whisparr takes its own name for the earlier file away, in a folder Cove made. The two run as
    // different users here.
    await sharedBetweenBothProducts(cove, COVE_SHARED);
    await download(instance, owned.id);
    const upgradePath = `${COVE_SHARED}/mine/Tushy Raw 2025-02-02 Owned Scene ${run}.mp4`;
    await pollUntil(
      async () => (await videoDetail(api, video.id)).files.map((file) => file.path).toSorted(),
      (paths) => JSON.stringify(paths) === JSON.stringify([upgradePath, ownPath].toSorted()),
      { timeoutMs: IMPORT_BUDGET_MS, label: "the video holds the upgrade beside the earlier file" },
    );
    const { device, number } = ownFileBefore;
    expect(await identityOf(cove, ownPath)).toMatchObject({ device, number });

    const fresh = await seedSiteScene(whisparr, {
      foreignId: `cove-e2e-titled-New-Scene-${run}`,
      title: `New Scene ${run}`,
      releaseDate: "2025-03-03",
    });
    await download(instance, fresh.id);
    const freshName = `Tushy Raw 2025-03-03 New Scene ${run}.mp4`;
    const arrived = await pollUntil(
      async () =>
        (await videosIn(api)).filter((held) =>
          held.files.some((file) => file.path.endsWith(`/${freshName}`)),
        ),
      (videos) => videos.length > 0,
      { timeoutMs: IMPORT_BUDGET_MS, label: "the library holds the download" },
    );
    expect(arrived.map((held) => held.files.length)).toEqual([1]);

    expect(await namingSettings(instance)).toEqual(namingAtConnect);
  } finally {
    await cleanup.unwind();
  }
});
