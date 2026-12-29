// Files that Whisparr downloaded with real products, and that Cove uses where Whisparr put them. The
// backend suite says when Whisparr is told of their delete. This shows that Whisparr then no longer
// wants the scene, also while the torrent client still has the file.
import { expect } from "@cove-extensions/e2e";
import { hostJobEnd, pathsOf, videosIn } from "@cove-extensions/e2e/cove-api";
import { pollUntil } from "@cove-extensions/e2e/poll";

import { download, seedSiteScene, startDownloads } from "../../lib/acquire-pipeline.mjs";
import { cleanupStack, test } from "../../lib/connected-fixture.mjs";
import { COVE_SHARED, SETTINGS_ROUTE } from "../../lib/contract.mjs";
import { cleanUpAfter, runLibrary } from "../../lib/job-steps.mjs";
import { namesIn, removeOnDisk, renameOnDisk, TREE_FOLDER } from "../../lib/tree-steps.mjs";
import {
  changeMediaManagement,
  exclusionsOf,
  rescan,
  sceneResource,
} from "../../lib/whisparr-instance.mjs";

test.describe.configure({ timeout: 900_000 });

test.use({ stashdbStub: true });

async function choose(api, deletedFileBehavior) {
  const saved = await api.put(SETTINGS_ROUTE, { connection: null, deletedFileBehavior });
  expect(saved.json?.settings.deletedFileBehavior, saved.text).toBe(deletedFileBehavior);
}

/** Has Whisparr download a monitored scene, and waits until Cove has a video for the file. */
async function arrive({ api, instance, run, whisparr }, name, releaseDate) {
  const before = new Set((await videosIn(api)).map((video) => video.id));
  const remoteId = `cove-e2e-${name}-${run}`;
  const { id } = await seedSiteScene(whisparr, { foreignId: remoteId, title: name, releaseDate });
  await download(instance, id);
  const [video] = await pollUntil(
    async () => (await videosIn(api)).filter((one) => !before.has(one.id)),
    (videos) => videos.length > 0,
    { timeoutMs: 120_000, label: `Cove to have a video for ${name}` },
  );
  const scene = await sceneResource(instance, remoteId);
  expect({ monitored: scene?.monitored, hasFile: scene?.hasFile }, name).toEqual({
    monitored: true,
    hasFile: true,
  });
  return { id, remoteId, videoId: video.id, path: pathsOf(video)[0] };
}

async function runClean(api) {
  const started = await api.post("/api/jobs/clean");
  expect(started.status, started.text).toBeLessThan(300);
  await hostJobEnd(api, started.json.jobId);
}

async function deleteWithFile(api, { videoId }) {
  const deleted = await api.delete(
    `/api/videos/${String(videoId)}?deleteFile=true&deleteGenerated=true`,
  );
  expect(deleted.status, deleted.text).toBeLessThan(300);
}

/** Whisparr wants a scene that is monitored and has no file, once it has read the folder again. */
async function expectNotWanted(instance, { id, remoteId }, { excluded }) {
  await rescan(instance, id);
  const scene = await sceneResource(instance, remoteId);
  const exclusions = (await exclusionsOf(instance)).filter((row) => row.foreignId === remoteId);
  expect({
    monitored: scene?.monitored,
    hasFile: scene?.hasFile,
    excluded: exclusions.length > 0,
  }).toEqual({ monitored: false, hasFile: false, excluded });
}

test("only a deleted download is no longer wanted by Whisparr, with and without a link and after a clean", async ({
  connected,
  isolatedCove,
}) => {
  const { api, instance, whisparr } = connected;
  const cove = isolatedCove.container;
  const cleanup = cleanupStack();
  try {
    await startDownloads({ isolatedCove, whisparr, cleanup });
    const linked = await arrive(connected, "linked", "2025-01-01");
    // With this on, Whisparr unmonitors a scene whose file is gone. A sync that moves the scene to the
    // folder for links must not count as that.
    await changeMediaManagement(instance, { autoUnmonitorPreviouslyDownloadedMovies: true });
    await runLibrary(api, "the sync that links the first download");
    const moved = await sceneResource(instance, linked.remoteId);
    expect({ monitored: moved?.monitored, hasFile: moved?.hasFile }).toEqual({
      monitored: true,
      hasFile: true,
    });
    await changeMediaManagement(instance, { autoUnmonitorPreviouslyDownloadedMovies: false });
    const linkFolder = `${COVE_SHARED}/${TREE_FOLDER}/${linked.remoteId}`;
    expect(await namesIn(cove, linkFolder)).toHaveLength(1);
    const inPlace = await arrive(connected, "in-place", "2025-01-02");
    const cleaned = await arrive(connected, "cleaned", "2025-01-03");
    const unmonitored = [
      expect.stringMatching(/1 scene unmonitored because you deleted its file\.$/),
    ];

    expect(
      await cleanUpAfter(api, "the linked download", () => deleteWithFile(api, linked)),
    ).toEqual(unmonitored);
    const afterDelete = await sceneResource(instance, linked.remoteId);
    expect(afterDelete?.monitored).toBe(false);
    expect(await namesIn(cove, linkFolder), "the torrent client still has the file").toHaveLength(
      1,
    );

    await choose(api, "exclude");
    expect(
      await cleanUpAfter(api, "the download in place", () => deleteWithFile(api, inPlace)),
    ).toEqual([expect.stringMatching(/1 scene excluded because you deleted its file\.$/)]);
    await expectNotWanted(instance, inPlace, { excluded: true });

    await choose(api, "unmonitor");
    await removeOnDisk(cove, cleaned.path);
    expect(await cleanUpAfter(api, "Cove's Clean", () => runClean(api))).toEqual(unmonitored);
    await expectNotWanted(instance, cleaned, { excluded: false });

    const renamed = await arrive(connected, "renamed", "2025-01-04");
    await renameOnDisk(cove, renamed.path, renamed.path.replace(/\.mp4$/, " again.mp4"));
    await rescan(instance, renamed.id);
    expect(
      await cleanUpAfter(api, "Clean before Cove has scanned the new name", () => runClean(api)),
    ).toEqual(["No link to a deleted file was found."]);
    const kept = await sceneResource(instance, renamed.remoteId);
    expect({ monitored: kept?.monitored, hasFile: kept?.hasFile }).toEqual({
      monitored: true,
      hasFile: true,
    });
  } finally {
    await cleanup.unwind();
  }
});
