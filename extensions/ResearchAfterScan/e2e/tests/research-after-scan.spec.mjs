import { hostJobEnd } from "@cove-extensions/e2e/cove-api";

import {
  expect,
  METADATA_SERVER,
  placeNewFile,
  runningResearchJob,
  scan,
  SILENT_METADATA_SERVER,
  test,
  useMetadataServers,
  videoAt,
} from "../lib/research-fixtures.mjs";

// Each test leaves no unmatched video behind, because the next scan takes every one of them.
const ONE_MATCHED = "Researched 1 video: 1 matched, 0 not matched.";

test(
  "a scan gives a new video its hash and its metadata, and the next scan starts nothing",
  { tag: "@smoke" },
  async ({ api, harness }) => {
    // The install loads the extension into a running Cove. Every later start of Cove loads it again.
    await harness.restart();
    await useMetadataServers(api, [METADATA_SERVER]);
    const path = await placeNewFile(harness.container);

    const runs = await scan(api);
    expect(runs).toHaveLength(1);
    expect(await hostJobEnd(api, runs[0].id)).toMatchObject({
      status: "completed",
      summary: ONE_MATCHED,
    });

    const researched = await videoAt(api, path);
    expect(researched.title).toBe("Harbour Lights");
    expect(researched.files[0].fingerprints).toContainEqual({
      type: "phash",
      value: expect.stringMatching(/^[0-9a-f]+$/),
    });

    expect(await scan(api)).toEqual([]);
    expect(await videoAt(api, path)).toEqual(researched);
  },
);

test("an older video is researched, and a title the user typed stays", async ({ api, harness }) => {
  await useMetadataServers(api, []);
  const path = await placeNewFile(harness.container);
  expect(await scan(api), "a run started with no metadata server").toEqual([]);

  const { id } = await videoAt(api, path);
  const saved = await api.put(`/api/videos/${String(id)}`, { title: "My own title" });
  expect(saved.ok, saved.text).toBe(true);

  await useMetadataServers(api, [METADATA_SERVER]);
  const [run] = await scan(api);
  expect(await hostJobEnd(api, run.id)).toMatchObject({
    status: "completed",
    summary: ONE_MATCHED,
  });

  expect(await videoAt(api, path)).toMatchObject({
    title: "My own title",
    details: "A walk along the harbour.",
  });
});

test("cancelling the run cancels Cove's Research job, and the next scan takes the video again", async ({
  api,
  harness,
}) => {
  await useMetadataServers(api, [SILENT_METADATA_SERVER]);
  await placeNewFile(harness.container);
  const [run] = await scan(api);
  const research = await runningResearchJob(api);

  const cancelled = await api.delete(`/api/jobs/${run.id}`);
  expect(cancelled.ok, cancelled.text).toBe(true);
  expect((await hostJobEnd(api, run.id)).status).toBe("cancelled");
  expect((await hostJobEnd(api, research.id)).status).toBe("cancelled");

  await useMetadataServers(api, [METADATA_SERVER]);
  const [next] = await scan(api);
  expect(await hostJobEnd(api, next.id)).toMatchObject({
    status: "completed",
    summary: ONE_MATCHED,
  });
});
