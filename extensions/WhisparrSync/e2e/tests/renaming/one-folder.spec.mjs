// A user who keeps every video in one folder. Whisparr downloads into folders of its own, Renamer moves each
// file, and Whisparr has to use, replace and delete the file at the place that Renamer chose.
import { expect } from "@cove-extensions/e2e";
import { hostJobEnd, pathsOf, videosIn } from "@cove-extensions/e2e/cove-api";
import { pollUntil } from "@cove-extensions/e2e/poll";

import { download, seedSiteScene, startDownloads } from "../../lib/acquire-pipeline.mjs";
import { RENAMER_ROUTE, test } from "../../lib/connected-fixture.mjs";
import { COVE_SHARED, WHISPARR_ROOT } from "../../lib/contract.mjs";
import { mediaUnder, sharedBetweenBothProducts } from "../../lib/disk-steps.mjs";
import { expectRecorded } from "../../lib/job-steps.mjs";
import { entryPath } from "../../lib/whisparr-instance.mjs";

const ONE_FOLDER = "all videos";
const FOLDER = `${COVE_SHARED}/${ONE_FOLDER}`;
const MOVE_BUDGET_MS = 90_000;

test.use({ stashdbStub: true, renamer: "enabled" });

test("downloads that Renamer moves to one folder are used, replaced and deleted there by Whisparr, and the torrents keep their files", async ({
  connected,
  isolatedCove,
}) => {
  const { api, cleanup, instance, run, whisparr } = connected;
  const cove = isolatedCove.container;
  const saved = await api.put(
    `${RENAMER_ROUTE}/data/options`,
    JSON.stringify({
      FilenameTemplate: "$title",
      FolderRoot: COVE_SHARED,
      FolderTemplate: ONE_FOLDER,
      AutoRenamerOnUpdate: true,
    }),
  );
  expect(saved.status, saved.text).toBe(200);
  const indexer = await startDownloads({ isolatedCove, whisparr, cleanup });

  /**
   * The scene's file in the one folder, under Renamer's name, once it is another than `earlier` and Whisparr
   * has it.
   */
  const fileInFolder = async ({ id, title }, earlier) => {
    const [path] = await pollUntil(
      async () => (await videosIn(api)).filter((video) => video.title === title).flatMap(pathsOf),
      (paths) =>
        paths.length === 1 && paths[0].startsWith(`${FOLDER}/${title}`) && paths[0] !== earlier,
      { timeoutMs: MOVE_BUDGET_MS, label: `Renamer to move the file of ${title}` },
    );
    await expectRecorded(instance, id, [path.replace(COVE_SHARED, WHISPARR_ROOT)]);
    expect(await entryPath(instance, id)).toBe(`${WHISPARR_ROOT}/${ONE_FOLDER}`);
    return path;
  };

  const scenes = [];
  for (const [index, releaseDate] of ["2025-04-01", "2025-04-02"].entries()) {
    const title = `Shared Folder ${String(index)} ${run}`;
    const scene = await seedSiteScene(whisparr, {
      foreignId: `cove-e2e-titled-${title.replaceAll(" ", "-")}`,
      title,
      releaseDate,
    });
    await download(instance, scene.id);
    scenes.push({ id: scene.id, title });
  }
  const [first, second] = scenes;
  const firstFile = await fileInFolder(first);
  const secondFile = await fileInFolder(second);

  await test.step("a scan leaves the files of the torrents out of the library", async () => {
    const config = (await api.get("/api/system/config")).json;
    const excluded = await api.put("/api/system/config", {
      ...config,
      excludePatterns: ["**/.downloads/**"],
    });
    expect(excluded.status, excluded.text).toBe(200);
    const started = await api.post("/api/jobs/scan");
    expect((await hostJobEnd(api, started.json.jobId)).status).toBe("completed");
    const inCove = (await videosIn(api)).flatMap(pathsOf);
    expect(inCove.filter((path) => path.startsWith(`${COVE_SHARED}/.downloads/`))).toEqual([]);
  });

  // Renamer made the folder, and a Whisparr that runs as another user has to be able to write in it.
  await sharedBetweenBothProducts(cove, COVE_SHARED);

  await test.step("a better copy takes the place of one file", async () => {
    const [held] = (await instance.get(`/api/v5/moviefile?movieId=${String(first.id)}`)).json;
    const lowered = await instance.put(`/api/v5/moviefile/${String(held.id)}`, {
      ...held,
      quality: { quality: { id: 1, name: "SDTV" }, revision: { version: 1 } },
    });
    expect(lowered.ok, lowered.text).toBe(true);
    await indexer.release("Better");
    await download(instance, first.id);
    const better = await fileInFolder(first, firstFile);
    expect(await mediaUnder(cove, FOLDER)).toEqual([better, secondFile].toSorted());
  });

  await test.step("a scene deleted in Whisparr takes its own file alone", async () => {
    const deleted = await instance.delete(`/api/v5/movie/${String(second.id)}?deleteFiles=true`);
    expect(deleted.ok, deleted.text).toBe(true);
    await pollUntil(
      () => mediaUnder(cove, FOLDER),
      (paths) => paths.length === 1 && !paths.includes(secondFile),
      { timeoutMs: MOVE_BUDGET_MS, label: "Whisparr to delete the file of the scene" },
    );
  });

  const torrents = await indexer.torrents();
  expect(torrents.map((torrent) => torrent.progress)).toEqual([1, 1, 1]);
  expect(await mediaUnder(cove, `${COVE_SHARED}/.downloads`)).toHaveLength(3);
});
