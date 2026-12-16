// A file Cove finds in a scan before anyone identifies its scene, with the setting that links new
// files turned on.
//
// The backend suite hands the extension the host's event itself. This establishes that Cove raises
// one when its Tagger saves a scene, that the event finds the saved identifier, and that the job it
// starts ends with Whisparr holding the file.
import { pollUntil } from "@cove-extensions/e2e/poll";
import { placeVideoUnregistered } from "@cove-extensions/e2e/seed-media";

import { expect, SPEC_BUDGET_MS, test } from "../../lib/connected-fixture.mjs";
import { EXTENSION_ID, SETTINGS_ROUTE } from "../../lib/contract.mjs";
import { STASHDB_STUB_SERVER } from "../../lib/provider-stub.mjs";
import { fileRowsAfter } from "../../lib/reflect-owned-steps.mjs";
import { hostJobs, videosIn } from "../../lib/steps.mjs";
import { sharedBetweenBothProducts } from "../../lib/tree-steps.mjs";
import { ownedFileRows } from "../../lib/whisparr-sync-fixtures.mjs";

const COVE_SHARED = "/shared";

// The first scene of the page the metadata service stand-in serves.
const SCENE_ID = "01a072ae-4d4a-7430-a086-019101c1c7df";

const JOB_BUDGET_MS = 120_000;

const linkJobsIn = async (api) =>
  (await hostJobs(api)).filter((job) => job.type === `ext:${EXTENSION_ID}:link-added-files`);

/** Waits until Cove holds `count` link jobs, none of them still going, and answers their summaries. */
async function linkJobSummaries(api, count, label) {
  const jobs = await pollUntil(
    () => linkJobsIn(api),
    (held) => held.length === count && held.every((job) => job.status === "completed"),
    { timeoutMs: JOB_BUDGET_MS, label },
  );
  return jobs
    .toSorted((one, other) => one.startedAt.localeCompare(other.startedAt))
    .map((job) => job.summary);
}

test.describe.configure({ timeout: SPEC_BUDGET_MS });

test.use({ ownedMedia: true, providers: ["stashdb"] });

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
  const saved = await api.put(SETTINGS_ROUTE, { connection: null, linkAfterScan: true });
  expect(saved.json?.linkAfterScan, `the setting was not saved: ${saved.text}`).toBe(true);

  const path = `${COVE_SHARED}/media/incoming/new file 1080p.mp4`;
  await placeVideoUnregistered({ container: isolatedCove.container, destPath: path });
  await sharedBetweenBothProducts(isolatedCove.container, COVE_SHARED);
  const scan = await api.post("/api/jobs/scan");
  expect(scan.status, `the scan was refused: ${scan.text}`).toBeLessThan(300);

  const unidentified =
    "Files whose scene carries no identifier in the metadata source Whisparr uses were not handed to Whisparr.";
  expect(await linkJobSummaries(api, 1, "the job the scan starts")).toEqual([unidentified]);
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

  expect(await linkJobSummaries(api, 2, "the job the identified scene starts")).toEqual([
    unidentified,
    "1 given a folder of their own, 1 linked, 1 recorded by Whisparr, 0 refused.",
  ]);
  const { settled, value, note } = await fileRowsAfter(instance, entry.id);
  expect(settled, `Whisparr reports no file for the scene; last read: ${note}`).toBe(true);
  expect(value).toHaveLength(1);
});
