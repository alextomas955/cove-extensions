// The backend suite hands the extension Cove's event itself. This shows that Cove raises one when
// its Tagger saves a scene, and that the event finds the saved identifier.
import { expect } from "@cove-extensions/e2e";
import { hostJobs, videosIn } from "@cove-extensions/e2e/cove-api";
import { pollUntil } from "@cove-extensions/e2e/poll";
import { placeVideoUnregistered } from "@cove-extensions/e2e/seed-media";

import { test } from "../../lib/connected-fixture.mjs";
import { COVE_SHARED, EXTENSION_ID, SETTINGS_ROUTE } from "../../lib/contract.mjs";
import { sharedBetweenBothProducts } from "../../lib/disk-steps.mjs";
import { followJob } from "../../lib/job-steps.mjs";
import { STASHDB_STUB_SERVER } from "../../lib/provider-stub.mjs";
import {
  changeMediaManagement,
  commandNamesWhenIdle,
  fileRowsAfter,
  recordedPaths,
  sceneResource,
  searching,
} from "../../lib/whisparr-instance.mjs";

// The first scene of the page the metadata service stand-in serves.
const SCENE_ID = "01a072ae-4d4a-7430-a086-019101c1c7df";

const JOB_START_BUDGET_MS = 120_000;

const linkJobsIn = async (api) =>
  (await hostJobs(api)).filter((job) => job.type === `ext:${EXTENSION_ID}:link-added-files`);

/** Waits for a link job other than the one `earlier` names, and follows it to its end. */
async function nextLinkJob(api, label, earlier) {
  const started = await pollUntil(
    async () => (await linkJobsIn(api)).find((job) => job.id !== earlier),
    (job) => job !== undefined,
    { timeoutMs: JOB_START_BUDGET_MS, label },
  );
  // The status answer names no job, so the id comes from the list.
  return { ...(await followJob(api, started.id, label)), id: started.id };
}

/** Saves the setting, adds a file and scans. Answers the job that the scan starts and the file's path. */
async function scanNewFile({ api, isolatedCove }, newVideoBehavior) {
  const saved = await api.put(SETTINGS_ROUTE, { connection: null, newVideoBehavior });
  expect(saved.json?.settings.newVideoBehavior, `the setting was not saved: ${saved.text}`).toBe(
    newVideoBehavior,
  );

  // The name states no quality, so only the video itself can.
  const path = `${COVE_SHARED}/media/incoming/new file.mp4`;
  await placeVideoUnregistered(isolatedCove, {
    fixtureName: "test-video-1080p.mp4",
    destPath: path,
  });
  await sharedBetweenBothProducts(isolatedCove.container, COVE_SHARED);
  const scan = await api.post("/api/jobs/scan");
  expect(scan.status, `the scan was refused: ${scan.text}`).toBeLessThan(300);
  return { path, afterScan: await nextLinkJob(api, "the job the scan starts") };
}

/** Has Cove's Tagger identify the scene of the file. Answers the job that this starts. */
async function identify(api, { path, afterScan }) {
  const video = (await videosIn(api)).find((held) =>
    (held.files ?? []).some((file) => file.path === path),
  );
  const identified = await api.post(`/api/videos/${String(video.id)}/metadata-server/import`, {
    endpoint: STASHDB_STUB_SERVER.endpoint,
    videoId: SCENE_ID,
    setCoverImage: false,
    setTags: false,
    setPerformers: false,
    setStudio: false,
  });
  expect(identified.status, `Cove did not save the scene: ${identified.text}`).toBe(200);
  return await nextLinkJob(api, "the job the identified scene starts", afterScan.id);
}

/** Expects Whisparr to record the file for the scene, with the quality of its video. */
async function expectRecorded(instance, sceneId, path) {
  const { settled, value, note } = await fileRowsAfter(instance, sceneId);
  expect(settled, `Whisparr reports no file for the scene; last read: ${note}`).toBe(true);
  expect(value.map((row) => row.path)).toEqual([path]);
  expect(value[0].quality.quality.resolution, "Whisparr recorded another quality").toBe(1080);
}

test.use({ ownedMedia: true, stashdbStub: true });

test("a file scanned before its scene is identified is linked when the Tagger identifies it, and Whisparr records the quality of its video", async ({
  api,
  connected,
  isolatedCove,
}) => {
  const { instance, whisparr } = connected;
  const entry = await whisparr.seedEntity({
    kind: "scene",
    foreignId: SCENE_ID,
    title: "Respiratory Dickstress",
    monitored: true,
  });
  // On in a new Whisparr. The fixture turns it off.
  await changeMediaManagement(instance, { enableMediaInfo: true });

  const scanned = await scanNewFile({ api, isolatedCove }, "link");
  expect(await recordedPaths(instance, entry.id)).toEqual([]);

  const afterTagger = await identify(api, scanned);
  expect(afterTagger.summary).toContain("1 file linked");
  await expectRecorded(instance, entry.id, scanned.path);
  expect(await linkJobsIn(api), "another link job was started").toHaveLength(2);
});

test("a scene that Whisparr does not have is added unmonitored with its file when the Tagger identifies it, and nothing is searched for", async ({
  api,
  connected,
  isolatedCove,
}) => {
  const { instance } = connected;
  await changeMediaManagement(instance, { enableMediaInfo: true });

  const scanned = await scanNewFile({ api, isolatedCove }, "addAndLink");
  expect(await sceneResource(instance, SCENE_ID)).toBeUndefined();

  const afterTagger = await identify(api, scanned);
  expect(afterTagger.summary).toBe("1 scene added, 1 file linked.");
  const scene = await sceneResource(instance, SCENE_ID);
  expect(scene?.monitored, "Whisparr does not have the scene unmonitored").toBe(false);
  await expectRecorded(instance, scene.id, scanned.path);
  expect(
    searching(await commandNamesWhenIdle(instance)),
    "a command whose name says it searches was run",
  ).toEqual([]);
  expect((await sceneResource(instance, SCENE_ID)).monitored).toBe(false);
});
