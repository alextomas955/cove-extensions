import { test, expect, ROUTE } from "../lib/renamer-fixtures.mjs";
import { seedVideo } from "@cove-extensions/e2e/seed-media";
import { followJob } from "../lib/job-steps.mjs";

test("scan-library counts and lists every seeded item without renaming any of them", async ({
  harness,
  api,
}) => {
  // The search below needs a part that only one name has.
  const stamp = Date.now();
  const names = [`scanalpha-${stamp}.mp4`, `scanbravo-${stamp}.mp4`];
  const videos = await Promise.all(names.map((destName) => seedVideo(harness, { destName })));
  const originalPaths = videos.map((v) => v.files[0].path);
  const seededFileIds = videos.map((v) => v.files[0].id);
  // A title that is not the filename, so a rename is due for both.
  for (const [i, video] of videos.entries()) {
    const titled = await api.put(`/api/videos/${video.id}`, { Title: `Scan ${i} ${stamp}` });
    expect(titled.ok, `setting the title returned ${titled.status}: ${titled.text}`).toBe(true);
  }

  const enqueue = await api.post(`${ROUTE}/scan-library`);
  expect(enqueue.status).toBe(202);
  const { jobId, runId } = enqueue.json;
  expect(typeof runId, `the enqueue carried no runId: ${enqueue.text}`).toBe("string");

  await followJob(api, jobId);

  const result = await api.get(`${ROUTE}/last-scan/${runId}`);
  expect(result.status).toBe(200);

  // Another run's id must not give this run's counts.
  const otherRun = await api.get(`${ROUTE}/last-scan/${"0".repeat(32)}`);
  expect(
    otherRun.status,
    `GET last-scan for a run that was never stored answered ${otherRun.status}: ${otherRun.text}`,
  ).toBe(404);

  const rows = await api.post(`${ROUTE}/scan-rows`, { Take: 500 });
  expect(rows.status).toBe(200);
  expect(rows.json.next, "the library no longer fits on one page").toBeNull();
  // The scan and the rows read the library on separate paths.
  expect(result.json.totalFiles).toBe(rows.json.rows.length);
  for (const [i, fileId] of seededFileIds.entries()) {
    const row = rows.json.rows.find((candidate) => candidate.fileId === fileId);
    expect(row?.oldFullPath).toBe(originalPaths[i]);
    expect(row.newFullPath, "no rename is due, so an unmoved file proves nothing").not.toBe(
      row.oldFullPath,
    );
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
