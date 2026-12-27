// A file Cove finds in a scan before anyone identifies its scene, with the setting that links new
// files turned on.
//
// The backend suite hands the extension the host's event itself. This establishes that Cove raises
// one when its Tagger saves a scene, that the event finds the saved identifier, and that the job it
// starts ends with Whisparr holding the file.
import { expect } from "@cove-extensions/e2e";
import { pollUntil } from "@cove-extensions/e2e/poll";
import { placeVideoUnregistered } from "@cove-extensions/e2e/seed-media";

import { SPEC_BUDGET_MS, test } from "../../lib/connected-fixture.mjs";
import { COVE_SHARED, EXTENSION_ID, SETTINGS_ROUTE } from "../../lib/contract.mjs";
import { videosIn } from "../../lib/cove-videos.mjs";
import { followJob, hostJobs } from "../../lib/job-steps.mjs";
import { STASHDB_STUB_SERVER } from "../../lib/provider-stub.mjs";
import { sharedBetweenBothProducts } from "../../lib/tree-steps.mjs";
import {
  changeMediaManagement,
  fileRowsAfter,
  ownedFileRows,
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
  return await followJob(api, started.id, label);
}

test.describe.configure({ timeout: SPEC_BUDGET_MS });

test.use({ ownedMedia: true, stashdbStub: true });

test("a file scanned before its scene is identified is linked when the Tagger identifies it", async ({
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
  const saved = await api.put(SETTINGS_ROUTE, { connection: null, linkAfterScan: true });
  expect(saved.json?.settings.linkAfterScan, `the setting was not saved: ${saved.text}`).toBe(true);

  const path = `${COVE_SHARED}/media/incoming/new file 1080p.mp4`;
  await placeVideoUnregistered({
    container: isolatedCove.container,
    fixtureName: "test-video-1080p.mp4",
    destPath: path,
  });
  await sharedBetweenBothProducts(isolatedCove.container, COVE_SHARED);
  const scan = await api.post("/api/jobs/scan");
  expect(scan.status, `the scan was refused: ${scan.text}`).toBeLessThan(300);

  const afterScan = await nextLinkJob(api, "the job the scan starts");
  expect(afterScan.summary).toBe(
    "Some files were not linked. Their videos have no ID from the metadata source Whisparr uses.",
  );
  expect(await ownedFileRows(instance, entry.id)).toEqual([]);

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

  const afterTagger = await nextLinkJob(api, "the job the identified scene starts", afterScan.id);
  expect(afterTagger.summary).toBe("1 folder created, 1 file linked, 1 imported by Whisparr.");
  expect(await linkJobsIn(api), "another link job was started").toHaveLength(2);
  const { settled, value, note } = await fileRowsAfter(instance, entry.id);
  expect(settled, `Whisparr reports no file for the scene; last read: ${note}`).toBe(true);
  expect(value).toHaveLength(1);
  // The linked name states no quality, so only the video itself can answer this.
  expect(value[0].relativePath).not.toContain("1080p");
  expect(value[0].quality.quality.resolution, "Whisparr recorded another quality").toBe(1080);
});
