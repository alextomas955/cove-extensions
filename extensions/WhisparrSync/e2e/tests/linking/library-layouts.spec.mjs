// A library that keeps the files of several scenes in one folder, under names that nothing can parse.
// Whisparr gets that folder for each of the scenes, and records Cove's own files in it.
import { expect } from "@cove-extensions/e2e";
import { videosIn } from "@cove-extensions/e2e/cove-api";
import { pollUntil } from "@cove-extensions/e2e/poll";

import { ownFile, setUpForSync, test } from "../../lib/connected-fixture.mjs";
import { COVE_SHARED, STASHDB_ENDPOINT } from "../../lib/contract.mjs";
import { identityOf, mediaUnder, namesIn } from "../../lib/disk-steps.mjs";
import { importRefusals } from "../../lib/extension-state.mjs";
import { expectRecorded, runLibrary } from "../../lib/job-steps.mjs";
import {
  commandNamesWhenIdle,
  entryPath,
  rescan,
  sceneResource,
} from "../../lib/whisparr-instance.mjs";

const FOLDER = `${COVE_SHARED}/media/mixed`;

/**
 * The names of each scene's files, the newest last. Neither a studio nor a date can be parsed out of any of
 * them. Two scenes are new to Whisparr, so that it is asked to add one to a folder that another has.
 */
const SCENES = [
  { names: ["IMG_0042.mp4", "8f14e45fceea167a5a36dedd4bea2543.mp4"], isInWhisparr: true },
  { names: ["clip (1).mp4", "2024-05-05_0007.mp4"], isInWhisparr: true },
  { names: ["VID_0001.mp4"], isInWhisparr: false },
  { names: ["VID_0002.mp4"], isInWhisparr: false },
];

const videoIdsIn = async (api) => (await videosIn(api)).map((video) => video.id).sort();

test.use({ instanceMount: COVE_SHARED, setupReady: false, stashdbStub: true });

async function seedLayout({ api, connected, isolatedCove }) {
  const { run, studio, whisparr } = connected;
  const scenes = [];
  for (const [index, { names, isInWhisparr }] of SCENES.entries()) {
    const remoteId = `cove-e2e-layout-scene-${run}-${String(index)}`;
    if (isInWhisparr) {
      await whisparr.seedEntity({
        kind: "scene",
        foreignId: remoteId,
        title: `Cove E2E Layout ${run} ${String(index)}`,
        monitored: true,
      });
    }
    for (const destName of names) {
      await ownFile({
        api,
        isolatedCove,
        instanceContainer: whisparr.container,
        instanceMount: COVE_SHARED,
        studio,
        destDir: FOLDER,
        destName,
        identity: { endpoint: STASHDB_ENDPOINT, remoteId },
      });
    }
    scenes.push({ remoteId, newest: `${FOLDER}/${names.at(-1)}` });
  }
  return scenes;
}

test("the scenes that share a folder are each given their own file in it, and a scene deleted in Whisparr takes that file alone", async ({
  api,
  connected,
  isolatedCove,
}) => {
  const { instance } = connected;
  const cove = isolatedCove.container;

  const seeded = await seedLayout({ api, connected, isolatedCove });
  await setUpForSync(api, isolatedCove);
  const files = await mediaUnder(cove, COVE_SHARED);
  const atTheTop = await namesIn(cove, COVE_SHARED);
  const videoIds = await videoIdsIn(api);

  await runLibrary(api, "the library run");

  const scenes = [];
  for (const { remoteId, newest } of seeded) {
    const entry = await sceneResource(instance, remoteId);
    expect(entry, `Whisparr has no scene for ${newest}`).toBeTruthy();
    scenes.push({ entryId: entry.id, newest });
  }

  const expectEachToHaveItsFile = async () => {
    for (const { entryId, newest } of scenes) {
      expect(await entryPath(instance, entryId)).toBe(FOLDER);
      await expectRecorded(instance, entryId, [newest]);
    }
  };
  await expectEachToHaveItsFile();
  for (const { entryId } of scenes) {
    await rescan(instance, entryId);
  }
  await expectEachToHaveItsFile();

  // Nothing was moved, copied, renamed or named a second time.
  expect(await mediaUnder(cove, COVE_SHARED)).toEqual(files);
  expect(await namesIn(cove, COVE_SHARED)).toEqual(atTheTop);
  for (const path of files) {
    expect((await identityOf(cove, path)).names, path).toBe(1);
  }

  // Whisparr reports each file it was given back to Cove.
  await commandNamesWhenIdle(instance);
  expect(await importRefusals(api)).toEqual([]);
  expect(await videoIdsIn(api)).toEqual(videoIds);

  const [gone] = scenes;
  const deleted = await instance.delete(`/api/v5/movie/${String(gone.entryId)}?deleteFiles=true`);
  expect(deleted.ok, deleted.text).toBe(true);
  const left = await pollUntil(
    () => mediaUnder(cove, COVE_SHARED),
    (paths) => !paths.includes(gone.newest),
    { timeoutMs: 60_000, label: "Whisparr to delete the file of the scene" },
  );
  expect(left).toEqual(files.filter((path) => path !== gone.newest));
});
