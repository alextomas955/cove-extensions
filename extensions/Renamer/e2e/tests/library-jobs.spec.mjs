import { test, expect, ROUTE } from "../lib/renamer-fixtures.mjs";
import { seedVideo } from "@cove-extensions/e2e/seed-media";
import { followJob } from "../lib/job-steps.mjs";

test("scan-library aggregates and pages every seeded item without mutating any of them", async ({
  harness,
  api,
}) => {
  // The search below needs a part that only one name has.
  const stamp = Date.now();
  const names = [`scanalpha-${stamp}.mp4`, `scanbravo-${stamp}.mp4`];
  const videos = await Promise.all(names.map((destName) => seedVideo(harness, { destName })));
  const originalPaths = videos.map((v) => v.files[0].path);
  const seededFileIds = videos.map((v) => v.files[0].id);

  const enqueue = await api.post(`${ROUTE}/scan-library`);
  expect(enqueue.status).toBe(202);
  const { jobId, runId } = enqueue.json;
  expect(typeof runId, `the enqueue carried no runId: ${enqueue.text}`).toBe("string");

  await followJob(api, jobId);

  const result = await api.get(`${ROUTE}/last-scan/${runId}`);
  expect(result.status).toBe(200);
  expect(result.json.totalFiles).toBeGreaterThanOrEqual(seededFileIds.length);
  const { willChange, attention, noChange } = result.json;
  expect(willChange + attention + noChange).toBe(result.json.totalFiles);

  // Another run's id must not give this run's counts.
  const otherRun = await api.get(`${ROUTE}/last-scan/${"0".repeat(32)}`);
  expect(
    otherRun.status,
    `GET last-scan for a run that was never stored answered ${otherRun.status}: ${otherRun.text}`,
  ).toBe(404);

  const rows = await api.post(`${ROUTE}/scan-rows`, { Take: 500 });
  expect(rows.status).toBe(200);
  const scannedFileIds = rows.json.rows.map((row) => row.fileId);
  for (const fileId of seededFileIds) {
    expect(scannedFileIds).toContain(fileId);
  }

  const searched = await api.post(`${ROUTE}/scan-rows`, { Take: 500, Query: `scanalpha-${stamp}` });
  expect(searched.status).toBe(200);
  const matchedFileIds = searched.json.rows.map((row) => row.fileId);
  expect(matchedFileIds).toContain(seededFileIds[0]);
  expect(matchedFileIds).not.toContain(seededFileIds[1]);

  for (let i = 0; i < videos.length; i++) {
    const current = await api.get(`/api/videos/${videos[i].id}`);
    expect(current.json.files[0].path).toBe(originalPaths[i]);
  }
});
