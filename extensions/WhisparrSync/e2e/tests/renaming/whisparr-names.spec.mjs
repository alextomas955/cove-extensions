// Whisparr's root folder is the library folder, so a download lands in the library, and an upgrade beside the
// file that it replaces.
import { expect } from "@cove-extensions/e2e";
import { pathsOf, videoDetail, videosIn } from "@cove-extensions/e2e/cove-api";
import { pollUntil } from "@cove-extensions/e2e/poll";

import { download, seedSiteScene, startDownloads } from "../../lib/acquire-pipeline.mjs";
import { ownFile, test } from "../../lib/connected-fixture.mjs";
import { COVE_SHARED, STASHDB_ENDPOINT, WHISPARR_ROOT } from "../../lib/contract.mjs";
import { identityOf, libraryMediaUnder } from "../../lib/disk-steps.mjs";
import { expectRecorded, linkMyFiles } from "../../lib/job-steps.mjs";
import { commandsNamed, namingSettings } from "../../lib/whisparr-instance.mjs";

const IMPORT_BUDGET_MS = 120_000;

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
  const { api, cleanup, instance, namingAtConnect, run, studio, whisparr } = connected;
  const cove = isolatedCove.container;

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
  const libraryBefore = await libraryMediaUnder(cove, COVE_SHARED);

  await linkMyFiles(api, studio, "the first linking run");

  await expectRecorded(instance, owned.id, [ownPath.replace(COVE_SHARED, WHISPARR_ROOT)]);
  expect(await libraryMediaUnder(cove, COVE_SHARED)).toEqual(libraryBefore);
  const attached = await commandsNamed(instance, "ManualImport");
  expect(attached, "the first run handed Whisparr no file").toHaveLength(1);

  await linkMyFiles(api, studio, "the second linking run");
  expect(await commandsNamed(instance, "ManualImport")).toEqual(attached);

  // Whisparr deletes the earlier file, in a folder Cove made. The two run as different users here, so the
  // import fails where that folder shuts Whisparr out.
  await download(instance, owned.id);
  const upgradePath = `${COVE_SHARED}/mine/Tushy Raw 2025-02-02 Owned Scene ${run}.mp4`;
  await pollUntil(
    async () => pathsOf(await videoDetail(api, video.id)),
    (paths) => paths.length === 1 && paths[0] === upgradePath,
    {
      timeoutMs: IMPORT_BUDGET_MS,
      label: "the video holds the upgrade in place of the earlier file",
    },
  );
  expect(await identityOf(cove, ownPath)).toBeNull();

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
});
