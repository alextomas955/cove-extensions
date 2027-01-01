// Whisparr reads a folder again for each moved file, and then examines every file there that no scene has yet.
// A real Whisparr shows here that one read of all its folders finds the files of many scenes, and that it keeps
// what it recorded of them.
import { expect } from "@cove-extensions/e2e";
import { hostJobEnd } from "@cove-extensions/e2e/cove-api";

import { ownFile, setUpForSync, test } from "../../lib/connected-fixture.mjs";
import { COVE_SHARED, STASHDB_ENDPOINT } from "../../lib/contract.mjs";
import { growOnDisk, mediaUnder, moveInCove } from "../../lib/disk-steps.mjs";
import { expectRecorded, filesUpdatedAfter, runLibrary } from "../../lib/job-steps.mjs";
import {
  commandRoster,
  entryPath,
  ownedFileRows,
  sceneResource,
} from "../../lib/whisparr-instance.mjs";

const FROM = `${COVE_SHARED}/media/before`;
const TO = `${COVE_SHARED}/media/after`;

// Enough for one read of all folders also where Cove splits the files over two jobs.
const NAMES = [..."abcdefghijklmn"];

test.use({ instanceMount: COVE_SHARED, setupReady: false, stashdbStub: true });

test("the files of many scenes that move together are found with one read of Whisparr's folders", async ({
  api,
  connected,
  isolatedCove,
}) => {
  test.slow();
  const { instance, run, studio, whisparr } = connected;
  const cove = isolatedCove.container;

  const scenes = [];
  for (const name of NAMES) {
    const remoteId = `cove-e2e-many-${run}-${name}`;
    await whisparr.seedEntity({
      kind: "scene",
      foreignId: remoteId,
      title: `Cove E2E Many ${run} ${name}`,
      monitored: true,
    });
    const video = await ownFile({
      api,
      isolatedCove,
      instanceContainer: whisparr.container,
      instanceMount: COVE_SHARED,
      studio,
      destDir: FROM,
      destName: `${name} 1080p WEBDL.mp4`,
      identity: { endpoint: STASHDB_ENDPOINT, remoteId },
    });
    await growOnDisk(cove, `${FROM}/${name} 1080p WEBDL.mp4`, name);
    scenes.push({ remoteId, video, file: `${name} 1080p WEBDL.mp4` });
  }
  // Cove then knows the new sizes, by which it finds out that Whisparr has the same files.
  const scan = await api.post("/api/jobs/scan");
  expect((await hostJobEnd(api, scan.json.jobId)).status).toBe("completed");
  await setUpForSync(api, isolatedCove);
  await runLibrary(api, "the library run");

  const recordOf = async ({ entryId }) => {
    const [{ quality, languages, releaseGroup }] = await ownedFileRows(instance, entryId);
    return { quality, languages, releaseGroup };
  };
  for (const scene of scenes) {
    scene.entryId = (await sceneResource(instance, scene.remoteId)).id;
    await expectRecorded(instance, scene.entryId, [`${FROM}/${scene.file}`]);
    scene.before = await recordOf(scene);
  }

  await filesUpdatedAfter(api, "the move", () =>
    moveInCove(
      api,
      cove,
      scenes.map((scene) => scene.video),
      TO,
    ),
  );

  for (const scene of scenes) {
    await expectRecorded(instance, scene.entryId, [`${TO}/${scene.file}`]);
    expect(await entryPath(instance, scene.entryId)).toBe(TO);
    expect(await recordOf(scene)).toEqual(scene.before);
    expect((await sceneResource(instance, scene.remoteId)).monitored).toBe(true);
  }
  expect(await mediaUnder(cove, COVE_SHARED)).toEqual(scenes.map((scene) => `${TO}/${scene.file}`));

  const reads = (await commandRoster(instance)).filter((command) => command.name === "RescanMovie");
  expect(reads.filter((command) => !command.body.movieId).length).toBeGreaterThan(0);
  expect(reads.filter((command) => command.body.movieId).length).toBeLessThan(scenes.length);
});
