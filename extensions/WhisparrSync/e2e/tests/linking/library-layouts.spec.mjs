// A library that keeps several scenes' files in one folder, under names nothing can parse.
// Whisparr refuses a second scene at a folder another scene uses, so each scene is registered at a
// folder of its own that holds a second name for each of its files.
//
// The tree is read through a shell, because the ignore file at its root hides it from Cove.
import { pollUntil } from "@cove-extensions/e2e/poll";
import { registerRootFolder } from "@cove-extensions/e2e/whisparr";

import {
  expect,
  ownFile,
  setUpForSync,
  SPEC_BUDGET_MS,
  test,
} from "../../lib/connected-fixture.mjs";
import { STASHDB_ENDPOINT } from "../../lib/contract.mjs";
import {
  callbackSecret,
  deliver,
  deliveryNaming,
  hostJobs,
  importRefusals,
  runLibrary,
  sizeOnDisk,
  videosIn,
  whisparrCaller,
} from "../../lib/steps.mjs";
import {
  distinctMediaUnder,
  IGNORE_FILE,
  ignoreFileIn,
  mediaUnder,
  namesIn,
  TREE_FOLDER,
} from "../../lib/tree-steps.mjs";
import { entryPath } from "../../lib/whisparr-sync-fixtures.mjs";

/** The volume both containers reach, which Cove already declares as a library root. */
const COVE_SHARED = "/shared";
const TREE_ROOT = `${COVE_SHARED}/${TREE_FOLDER}`;

/** The one folder every file below sits in, which is also Whisparr's root folder. */
const FOLDER = `${COVE_SHARED}/media`;

/** The names of each scene's files. Neither a studio nor a date can be parsed out of any of them. */
const FILES_PER_SCENE = [
  ["IMG_0042.mp4", "8f14e45fceea167a5a36dedd4bea2543.mp4"],
  ["clip (1).mp4", "2024-05-05_0007.mp4"],
];

const SCAN_BUDGET_MS = 240_000;

const videoIdsIn = async (api) => (await videosIn(api)).map((video) => video.id).sort();

test.describe.configure({ timeout: SPEC_BUDGET_MS });

test.use({ instanceMount: COVE_SHARED, setupReady: false });

/** Seeds one scene on Whisparr per entry of FILES_PER_SCENE, and its files in Cove. */
async function seedLayout({ api, connected, isolatedCove }) {
  const { run, studio, whisparr } = connected;
  const scenes = [];
  for (const [index, names] of FILES_PER_SCENE.entries()) {
    const remoteId = `cove-e2e-layout-scene-${run}-${String(index)}`;
    const entry = await whisparr.seedEntity({
      kind: "scene",
      foreignId: remoteId,
      title: `Cove E2E Layout ${run} ${String(index)}`,
      monitored: true,
    });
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
    scenes.push({ entryId: entry.id, remoteId, names });
  }
  return scenes;
}

test("each scene sharing one folder gets a folder of linked names, which neither Cove's scan nor Whisparr's report turns into new videos", async ({
  api,
  connected,
  isolatedCove,
}) => {
  const { instance, whisparr } = connected;
  const cove = isolatedCove.container;

  const scenes = await seedLayout({ api, connected, isolatedCove });
  await setUpForSync(api, isolatedCove);

  // Whisparr reports a file only under a root it declares. Declared before the run, which reads the
  // roots and leaves them cached for the delivery below.
  await registerRootFolder(whisparr.container, instance, COVE_SHARED);

  expect((await namesIn(cove, FOLDER)).toSorted()).toEqual(FILES_PER_SCENE.flat().toSorted());
  expect(await namesIn(cove, TREE_ROOT), "the tree was built before the run").toEqual([
    IGNORE_FILE,
  ]);

  const libraryNames = await mediaUnder(cove, COVE_SHARED);
  const filesOnDisk = await distinctMediaUnder(cove, COVE_SHARED);
  const videoIds = await videoIdsIn(api);

  const run = await runLibrary(api, "the library run");

  const linkPaths = [];
  for (const { entryId, names, remoteId } of scenes) {
    const folder = `${TREE_ROOT}/${remoteId}`;
    const linked = await namesIn(cove, folder);
    expect(linked, `${folder} after a run that reported "${String(run.summary)}"`).toHaveLength(
      names.length,
    );
    expect(await entryPath(instance, entryId), "Whisparr holds the scene elsewhere").toBe(folder);
    linkPaths.push(...linked.map((name) => `${folder}/${name}`));
  }

  // More names over the same number of files is what tells a link from a copy.
  expect(await mediaUnder(cove, COVE_SHARED)).toEqual([...libraryNames, ...linkPaths].sort());
  expect(await distinctMediaUnder(cove, COVE_SHARED), "a file was copied").toBe(filesOnDisk);

  expect(run.summary).toContain(
    `${String(scenes.length)} given a folder of their own, ${String(linkPaths.length)} linked`,
  );

  expect(await ignoreFileIn(cove, TREE_ROOT), "the ignore file does not exclude everything").toBe(
    "*",
  );
  const scan = await api.post("/api/jobs/scan");
  expect(scan.status, `the scan was refused: ${scan.text.slice(0, 300)}`).toBeLessThan(400);
  const scanned = await pollUntil(
    async () => (await hostJobs(api)).find((job) => job.id === scan.json.jobId)?.status,
    (status) => ["completed", "failed", "cancelled"].includes(status),
    { timeoutMs: SCAN_BUDGET_MS, intervalMs: 2_000, label: "Cove's own library scan to finish" },
  );
  expect(scanned).toBe("completed");
  expect(await videoIdsIn(api), "the scan found the names in the tree").toEqual(videoIds);

  // Whisparr reports back a file the run handed it, whose bytes the library already holds.
  const atTheTop = await namesIn(cove, COVE_SHARED);
  await deliver(
    whisparrCaller(() => isolatedCove.baseUrl, { secret: await callbackSecret(api) }),
    deliveryNaming({ path: linkPaths[0], size: await sizeOnDisk(isolatedCove, linkPaths[0]) }),
    "the callback refused the delivery",
  );
  // A refused delivery would also add nothing.
  expect(await importRefusals(api)).toEqual([]);
  expect(await videoIdsIn(api), "the delivery added a video").toEqual(videoIds);
  expect(await namesIn(cove, COVE_SHARED), "the delivery added a name to the library").toEqual(
    atTheTop,
  );
});
