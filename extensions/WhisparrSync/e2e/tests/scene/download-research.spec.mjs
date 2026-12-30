// What Cove's Research does with a download: it fills in what is missing, and leaves a video alone whose
// file is another scene than Whisparr said. The scan and the job "Researching videos" are Cove's own.
import { expect } from "@cove-extensions/e2e";
import { hostJobs, setMetadataServers, videoDetail, videosIn } from "@cove-extensions/e2e/cove-api";
import { pollUntil } from "@cove-extensions/e2e/poll";

import { test } from "../../lib/connected-fixture.mjs";
import {
  callbackSecret,
  deliver,
  deliveryNaming,
  placeForDelivery,
  sizeOnDisk,
  whisparrCaller,
} from "../../lib/delivery-steps.mjs";
import {
  everyFileIsOf,
  STASHDB_STUB_SERVER,
  THEPORNDB_STUB_SERVER,
  titledSceneId,
} from "../../lib/provider-stub.mjs";

// The scan starts when no file has come for some seconds, and the research at a wake after the scan.
const RESEARCH_BUDGET_MS = 120_000;

const VIDEO_SECONDS = 30;

const { endpoint } = STASHDB_STUB_SERVER;

test.use({ setupReady: false, stashdbStub: true });

// The scene that Whisparr said is `sceneId`. Answers the video that Cove made of the file.
async function download({ api, isolatedCove }, sceneId) {
  const file = await placeForDelivery(isolatedCove);
  // The test video is too short and too small for the two hashes that Research compares.
  const longer = await isolatedCove.container.exec(
    [
      "sh",
      "-c",
      `ffmpeg -v error -y -f lavfi -i testsrc2=duration=${String(VIDEO_SECONDS)}:size=320x240 ${file.covePath}`,
    ],
    { user: "cove" },
  );
  expect(longer.exitCode, longer.output).toBe(0);
  const size = await sizeOnDisk(isolatedCove.container, file.covePath);
  const body = deliveryNaming({ path: file.reportedPath, size });
  body.movie.stashId = sceneId;
  await deliver(
    whisparrCaller(() => isolatedCove.baseUrl, { secret: await callbackSecret(api) }),
    body,
    "the callback refused a delivery with the secret",
  );
  const [video] = await videosIn(api);
  return await videoDetail(api, video.id);
}

// Cove's own list of the videos whose link is in question.
const questionedLinks = async (api) => {
  const listed = await api.post("/api/videos/find", {
    objectFilter: { researchOutcomeCriterion: { value: "LinkQuestioned", modifier: "EQUALS" } },
  });
  expect(listed.ok, listed.text).toBe(true);
  return listed.json.items.map(({ id }) => id);
};

// What Research could change of a video.
const detailsOf = ({ title, date, details, studioId, tags, performers, organized }) => ({
  title,
  date,
  details,
  studioId,
  tags: tags.map(({ name }) => name),
  performers: performers.map(({ name }) => name),
  organized,
});

test("a download gets the ID it lacks, keeps what the user changed, and a restart of Cove does not stop that", async ({
  isolatedCove,
  connected,
}) => {
  const { api, studio, whisparr } = connected;
  const sceneId = titledSceneId("Northern Lantern");
  await setMetadataServers(api, [STASHDB_STUB_SERVER, THEPORNDB_STUB_SERVER]);
  await everyFileIsOf(whisparr, sceneId, VIDEO_SECONDS);
  const video = await download({ api, isolatedCove }, sceneId);
  expect(video.remoteIds).toEqual([{ endpoint, remoteId: sceneId }]);
  expect(video.studioName).toBe("Lantern House");

  const tag = await api.post("/api/tags", { name: "Harbour" });
  expect(tag.ok, tag.text).toBe(true);
  const changed = await api.put(`/api/videos/${String(video.id)}`, {
    title: "A walk with lanterns",
    date: "2020-05-06",
    studioId: studio.id,
    tagIds: [tag.json.id],
  });
  expect(changed.ok, changed.text).toBe(true);
  const kept = detailsOf(await videoDetail(api, video.id));
  expect(kept).toMatchObject({
    title: "A walk with lanterns",
    date: "2020-05-06",
    studioId: studio.id,
    tags: ["Harbour"],
    organized: false,
  });
  await isolatedCove.restart();

  const researched = await pollUntil(
    () => videoDetail(api, video.id),
    ({ remoteIds }) => remoteIds.length > 1,
    { timeoutMs: RESEARCH_BUDGET_MS, label: "Cove to add the ID on the second metadata server" },
  );
  expect(researched.remoteIds).toEqual([
    { endpoint, remoteId: sceneId },
    { endpoint: THEPORNDB_STUB_SERVER.endpoint, remoteId: sceneId },
  ]);
  expect(detailsOf(researched)).toEqual(kept);
  expect(await questionedLinks(api)).toEqual([]);
});

test("a download that is another scene is left as it is, and is in the list of questioned links", async ({
  isolatedCove,
  connected,
}) => {
  const { api, whisparr } = connected;
  const linkedId = titledSceneId("Harbour Lights");
  await everyFileIsOf(whisparr, titledSceneId("Northern Lantern"), VIDEO_SECONDS);
  const video = await download({ api, isolatedCove }, linkedId);

  const inQuestion = await pollUntil(
    () => questionedLinks(api),
    (ids) => ids.length > 0,
    {
      timeoutMs: RESEARCH_BUDGET_MS,
      label: "Cove to find a scene that fits the file better",
    },
  );

  expect(inQuestion).toEqual([video.id]);
  const researched = await videoDetail(api, video.id);
  expect(researched.remoteIds).toEqual([{ endpoint, remoteId: linkedId }]);
  expect(researched.files[0].fingerprints.map(({ type }) => type).sort()).toEqual([
    "oshash",
    "phash",
  ]);
  expect(detailsOf(researched)).toEqual(detailsOf(video));
  const run = (await hostJobs(api)).find(({ type }) => type === "identify");
  expect(run.summary).toContain("1 linked to a scene the evidence does not support");
  expect(run.summary).not.toContain("Dry run");
});
