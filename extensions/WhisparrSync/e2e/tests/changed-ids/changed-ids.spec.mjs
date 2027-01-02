// The backend suite changes the ID in the database and hands the extension Cove's event itself. This shows
// that Cove raises one when another scene is used and when an ID is typed, and what a real Whisparr then holds
// and deletes.
import { expect } from "@cove-extensions/e2e";
import { fileOf, videoDetail, videosIn } from "@cove-extensions/e2e/cove-api";
import { pollUntil } from "@cove-extensions/e2e/poll";
import { placeVideoUnregistered } from "@cove-extensions/e2e/seed-media";

import { download, seedSiteScene, startDownloads } from "../../lib/acquire-pipeline.mjs";
import { RENAMER_ROUTE, test } from "../../lib/connected-fixture.mjs";
import { COVE_SHARED, STASHDB_ENDPOINT, WHISPARR_ROOT } from "../../lib/contract.mjs";
import { identityOf, sharedBetweenBothProducts } from "../../lib/disk-steps.mjs";
import { restartWorker } from "../../lib/extension-state.mjs";
import {
  cleanUpAfter,
  expectRecorded,
  filesUpdatedAfter,
  syncMyScenes,
} from "../../lib/job-steps.mjs";
import { STASHDB_STUB_SERVER, titledSceneId } from "../../lib/provider-stub.mjs";
import {
  commandNamesWhenIdle,
  exclusionsOf,
  fileRowsAfter,
  recordedPaths,
  rescan,
  sceneResource,
} from "../../lib/whisparr-instance.mjs";

const UNMONITORED = "1 scene unmonitored because its video has another ID now.";

async function stateOf(instance, remoteId) {
  const { monitored, hasFile } = await sceneResource(instance, remoteId);
  return { monitored, hasFile };
}

const idOf = async (instance, remoteId) => (await sceneResource(instance, remoteId)).id;

/** Whisparr has the video's one file for the new scene only. Answers the file. */
async function expectMoved({ connected, isolatedCove }, { videoId, oldId, newId, mount, names }) {
  const { api, instance } = connected;
  const cove = isolatedCove.container;
  expect(await stateOf(instance, oldId)).toEqual({ monitored: false, hasFile: false });
  // Whisparr can still be importing the file when the job ends.
  await expect
    .poll(() => stateOf(instance, newId), { timeout: 120_000 })
    .toEqual({ monitored: true, hasFile: true });
  expect(await exclusionsOf(instance)).toEqual([]);
  const { path } = await fileOf(api, videoId);
  await expectRecorded(instance, await idOf(instance, oldId), []);
  await expectRecorded(instance, await idOf(instance, newId), [path.replace(COVE_SHARED, mount)]);
  const file = await identityOf(cove, path);
  expect(file?.names).toBe(names);
  return { path, file };
}

/** Has Whisparr import another file for the scene, as it does with a better release of it. */
async function importAnother({ connected, isolatedCove }, { remoteId, like, mount }) {
  const { api, instance } = connected;
  const known = new Set((await videosIn(api)).map((video) => video.id));
  // A hidden folder, which Cove's scan skips.
  const file = `/.another/${remoteId} 1080p.mp4`;
  await placeVideoUnregistered(isolatedCove, {
    fixtureName: "test-video-1080p.mp4",
    destPath: `${COVE_SHARED}${file}`,
  });
  await sharedBetweenBothProducts(isolatedCove.container, COVE_SHARED);
  const { id } = await sceneResource(instance, remoteId);
  const { quality, languages } = like;
  const sent = await instance.post("/api/v5/command", {
    name: "ManualImport",
    importMode: "copy",
    files: [{ path: `${mount}${file}`, movieId: id, quality, languages }],
  });
  expect(sent.ok, sent.text).toBe(true);
  await pollUntil(
    async () => (await videosIn(api)).filter((video) => !known.has(video.id)),
    (videos) => videos.length === 1,
    { timeoutMs: 120_000, label: "Cove to have a video of its own for the other file" },
  );
}

/**
 * Whisparr keeps one file for the scene, named as `fileName`, also when it reads the folder again. Renamer gives
 * that file its name after the import.
 */
async function expectAnotherFile(instance, remoteId, fileName) {
  const id = await idOf(instance, remoteId);
  const recorded = await pollUntil(
    () => recordedPaths(instance, id),
    (paths) => paths.length === 1 && fileName.test(paths[0]),
    { timeoutMs: 90_000, label: "Whisparr to have the other file under its name" },
  );
  await commandNamesWhenIdle(instance);
  await rescan(instance, id);
  expect(await recordedPaths(instance, id)).toEqual(recorded);
}

async function deleteWithFile(api, videoId) {
  const deleted = await api.delete(
    `/api/videos/${String(videoId)}?deleteFile=true&deleteGenerated=true`,
  );
  expect(deleted.status, deleted.text).toBeLessThan(300);
}

for (const { whose, renamer, fileName, otherName } of [
  {
    whose: "Whisparr's name",
    renamer: null,
    fileName: /\.mp4$/,
    otherName: / 1080p\.mp4$/,
  },
  {
    whose: "a name that Renamer changes with the ID",
    renamer: "enabled",
    fileName: /\/Northern Lantern\.mp4$/,
    otherName: /\/Harbour Lights\.mp4$/,
  },
]) {
  test.describe(`with ${whose}`, () => {
    test.use({ stashdbStub: true, renamer });

    test("a downloaded file goes to the scene that is used in its place, and Whisparr can no longer delete it for the old one", async ({
      connected,
      isolatedCove,
    }) => {
      const { api, cleanup, instance, whisparr } = connected;
      const cove = isolatedCove.container;
      if (renamer !== null) {
        const saved = await api.put(
          `${RENAMER_ROUTE}/data/options`,
          JSON.stringify({ FilenameTemplate: "$title", AutoRenamerOnUpdate: true }),
        );
        expect(saved.status, saved.text).toBe(200);
      }

      const oldId = titledSceneId("Harbour Lights");
      const newId = titledSceneId("Northern Lantern");
      const known = new Set((await videosIn(api)).map((video) => video.id));
      await startDownloads({ isolatedCove, whisparr, cleanup });
      const { id } = await seedSiteScene(whisparr, {
        foreignId: oldId,
        title: "Harbour Lights",
        releaseDate: "2025-01-01",
      });
      await whisparr.seedEntity({
        kind: "scene",
        foreignId: newId,
        title: "Northern Lantern",
        monitored: true,
      });
      const downloaded = await download(instance, id);
      const [video] = await pollUntil(
        async () => (await videosIn(api)).filter((one) => !known.has(one.id)),
        (videos) => videos.length > 0,
        { timeoutMs: 120_000, label: "Cove to have a video for the download" },
      );
      const { endpoint } = STASHDB_STUB_SERVER;
      expect((await videoDetail(api, video.id)).remoteIds).toEqual([{ endpoint, remoteId: oldId }]);

      const said = await filesUpdatedAfter(api, "the other scene is used", async () => {
        const used = await api.post(`/api/videos/${String(video.id)}/metadata-server/import`, {
          endpoint,
          videoId: newId,
          setCoverImage: false,
          replacesLinks: [{ endpoint, remoteId: oldId }],
        });
        expect(used.ok, used.text).toBe(true);
      });
      expect(said.join(" ")).toContain(UNMONITORED);
      await pollUntil(
        async () => (await fileOf(api, video.id)).path,
        (path) => fileName.test(path),
        { timeoutMs: 90_000, label: "the file to have its name" },
      );
      // The library's name and the torrent client's.
      const moved = await expectMoved(
        { connected, isolatedCove },
        { videoId: video.id, oldId, newId, mount: WHISPARR_ROOT, names: 2 },
      );

      await importAnother(
        { connected, isolatedCove },
        { remoteId: oldId, like: downloaded, mount: WHISPARR_ROOT },
      );
      await expectAnotherFile(instance, oldId, otherName);
      expect(await identityOf(cove, moved.path)).toEqual(moved.file);

      await cleanUpAfter(api, "the delete", () => deleteWithFile(api, video.id));
      expect((await stateOf(instance, newId)).monitored).toBe(false);
      expect((await stateOf(instance, oldId)).hasFile).toBe(true);
    });
  });
}

test.describe("with a file of my own", () => {
  test.use({ ownedMedia: true, stashdbStub: true });

  test("a file of mine goes to the scene whose ID is typed in while Whisparr is off, once Whisparr answers", async ({
    connected,
    isolatedCove,
  }) => {
    const { api, instance, owned, run, studio, whisparr } = connected;
    const cove = isolatedCove.container;
    const oldId = owned.registeredAs;
    const newId = `cove-e2e-other-scene-${run}`;
    const videoId = owned.video.id;
    await whisparr.seedEntity({
      kind: "scene",
      foreignId: newId,
      title: "Northern Lantern",
      monitored: true,
    });
    await syncMyScenes(api, studio, "the sync");
    const linked = await fileRowsAfter(instance, owned.entryId);
    expect(linked.settled, `Whisparr has no file; last read: ${linked.note}`).toBe(true);
    const { path } = await fileOf(api, videoId);
    expect(linked.value.map((row) => row.path)).toEqual([path]);

    const whileOff = await filesUpdatedAfter(
      api,
      "an ID is typed while Whisparr is off",
      async () => {
        await whisparr.stopApp();
        const typed = await api.put(`/api/videos/${String(videoId)}`, {
          remoteIds: [{ endpoint: STASHDB_ENDPOINT, remoteId: newId }],
        });
        expect(typed.ok, typed.text).toBe(true);
      },
    );
    expect(whileOff).toEqual([
      "Cove could not reach Whisparr. Check that Whisparr is running. Nothing was changed. Cove tries again by itself.",
    ]);

    const said = await filesUpdatedAfter(api, "Whisparr is back", async () => {
      await whisparr.startApp();
      // The worker asks Whisparr again with each of its passes, and the first is at its start.
      await restartWorker(api);
    });
    expect(said.join(" ")).toContain(UNMONITORED);
    const moved = await expectMoved(
      { connected, isolatedCove },
      { videoId, oldId, newId, mount: COVE_SHARED, names: 1 },
    );
    expect(moved.path).toBe(path);

    await importAnother(
      { connected, isolatedCove },
      { remoteId: oldId, like: linked.value[0], mount: COVE_SHARED },
    );
    await expectAnotherFile(instance, oldId, / 1080p\.mp4$/);
    expect(await identityOf(cove, moved.path)).toEqual(moved.file);

    await cleanUpAfter(api, "the delete", () => deleteWithFile(api, videoId));
    expect(await identityOf(cove, path)).toBeNull();
    expect((await stateOf(instance, newId)).monitored).toBe(false);
    expect(await recordedPaths(instance, owned.entryId)).toHaveLength(1);
  });
});
