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
import { restartWorker } from "../../lib/extension-state.mjs";
import { cleanUpAfter, jobsAfter, linkMyFiles } from "../../lib/job-steps.mjs";
import { STASHDB_STUB_SERVER, titledSceneId } from "../../lib/provider-stub.mjs";
import {
  changedLongAgo,
  identityOf,
  namesIn,
  sharedBetweenBothProducts,
  TREE_FOLDER,
} from "../../lib/tree-steps.mjs";
import {
  commandNamesWhenIdle,
  exclusionsOf,
  fileRowsAfter,
  ownedFileRows,
  rescan,
  sceneResource,
} from "../../lib/whisparr-instance.mjs";

const UNMONITORED = "1 scene unmonitored because its video has another ID now.";

const linkFolder = (remoteId) => `${COVE_SHARED}/${TREE_FOLDER}/${remoteId}`;

const movesAfter = (api, act) =>
  jobsAfter(api, "move-files-to-new-scenes", "the job after the change of the ID", act);

async function stateOf(instance, remoteId) {
  const { monitored, hasFile } = await sceneResource(instance, remoteId);
  return { monitored, hasFile };
}

/** Whisparr has the video's one file for the new scene only. Answers the file. */
async function expectMoved({ connected, isolatedCove }, { videoId, oldId, newId, names }) {
  const { api, instance } = connected;
  const cove = isolatedCove.container;
  expect(await stateOf(instance, oldId)).toEqual({ monitored: false, hasFile: false });
  expect(await stateOf(instance, newId)).toEqual({ monitored: true, hasFile: true });
  expect(await exclusionsOf(instance)).toEqual([]);
  expect(await namesIn(cove, linkFolder(oldId))).toEqual([]);
  const [link, ...others] = await namesIn(cove, linkFolder(newId));
  expect(others).toEqual([]);

  const { path } = await fileOf(api, videoId);
  const file = await identityOf(cove, path);
  expect(file?.names).toBe(names);
  expect(await identityOf(cove, `${linkFolder(newId)}/${link}`)).toEqual(file);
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

/** Whisparr keeps the scene's one file in that folder, also when it reads the folder again. */
async function expectKeptIn(instance, remoteId, folder) {
  await commandNamesWhenIdle(instance);
  const { id } = await sceneResource(instance, remoteId);
  const [row, ...others] = await ownedFileRows(instance, id);
  expect(others).toEqual([]);
  expect(row?.path).toContain(folder);
  await rescan(instance, id);
  expect((await ownedFileRows(instance, id)).map(({ path }) => path)).toEqual([row.path]);
}

async function deleteWithFile(api, videoId) {
  const deleted = await api.delete(
    `/api/videos/${String(videoId)}?deleteFile=true&deleteGenerated=true`,
  );
  expect(deleted.status, deleted.text).toBeLessThan(300);
}

for (const { whose, renamer, fileName } of [
  { whose: "Whisparr's name", renamer: null, fileName: /\.mp4$/ },
  {
    whose: "a name that Renamer changes with the ID",
    renamer: "enabled",
    fileName: /\/Northern Lantern\.mp4$/,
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

      const said = await movesAfter(api, async () => {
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
      // The library's name, the torrent client's and the link.
      const moved = await expectMoved(
        { connected, isolatedCove },
        { videoId: video.id, oldId, newId, names: 3 },
      );

      // Whisparr puts it in its own folder for the scene, beside the moved file.
      await jobsAfter(api, "link-new-downloads", "the job that links the other file", () =>
        importAnother(
          { connected, isolatedCove },
          { remoteId: oldId, like: downloaded, mount: WHISPARR_ROOT },
        ),
      );
      await expectKeptIn(instance, oldId, `/${TREE_FOLDER}/${oldId}/`);
      expect(await identityOf(cove, moved.path)).toEqual(moved.file);

      await cleanUpAfter(api, "the delete", () => deleteWithFile(api, video.id));
      expect((await stateOf(instance, newId)).monitored).toBe(false);
      expect((await stateOf(instance, oldId)).hasFile).toBe(true);
    });
  });
}

test.describe("with a file of my own", () => {
  test.use({ ownedMedia: true, stashdbStub: true });

  test("a linked file goes to the scene whose ID is typed in while Whisparr is off, once Whisparr answers", async ({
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
    await linkMyFiles(api, studio, "the linking run");
    const linked = await fileRowsAfter(instance, owned.entryId);
    expect(linked.settled, `Whisparr has no file; last read: ${linked.note}`).toBe(true);
    expect(await namesIn(cove, linkFolder(oldId))).toHaveLength(1);

    const whileOff = await movesAfter(api, async () => {
      await whisparr.stopApp();
      const typed = await api.put(`/api/videos/${String(videoId)}`, {
        remoteIds: [{ endpoint: STASHDB_ENDPOINT, remoteId: newId }],
      });
      expect(typed.ok, typed.text).toBe(true);
    });
    expect(whileOff).toEqual([
      "Nothing was changed. Cove could not reach Whisparr. Check that Whisparr is running.",
    ]);
    expect(await namesIn(cove, linkFolder(oldId))).toHaveLength(1);

    const said = await movesAfter(api, async () => {
      await whisparr.startApp();
      // The worker asks Whisparr again with each of its passes, and the first is at its start.
      await restartWorker(api);
    });
    expect(said.join(" ")).toContain(UNMONITORED);
    // The library's name and the link.
    const moved = await expectMoved(
      { connected, isolatedCove },
      { videoId, oldId, newId, names: 2 },
    );

    await importAnother(
      { connected, isolatedCove },
      { remoteId: oldId, like: linked.value[0], mount: COVE_SHARED },
    );
    await expectKeptIn(instance, oldId, "/media/scenes/");
    expect(await identityOf(cove, moved.path)).toEqual(moved.file);

    // A link is kept while its file changed recently.
    await changedLongAgo(cove, moved.path);
    await cleanUpAfter(api, "the delete", () => deleteWithFile(api, videoId));
    expect(await namesIn(cove, linkFolder(newId))).toEqual([]);
    expect((await stateOf(instance, newId)).monitored).toBe(false);
    expect(await ownedFileRows(instance, owned.entryId)).toHaveLength(1);
  });
});
