// /data2 is a tmpfs, so a move from /data must copy, verify and delete.
import { test, expect, seedVideo, EXTENSION_ID } from "../lib/renamer-fixtures.mjs";
import { renameVideos } from "../lib/job-steps.mjs";
import { assertLandedAt } from "../lib/rename-assertions.mjs";

async function deviceIds(container, paths) {
  const probe = await container.exec(["stat", "-L", "-c", "%d", ...paths]);
  expect(probe.exitCode, `stat failed: ${probe.output}`).toBe(0);
  return probe.stdout.trim().split(/\s+/);
}

async function sha256(container, path) {
  const sum = await container.exec(["sha256sum", path]);
  expect(sum.exitCode, `sha256sum failed: ${sum.output}`).toBe(0);
  return sum.stdout.split(" ")[0];
}

test("a move onto another filesystem keeps the content and removes the source", async ({
  harness,
  api,
  restoredOptions: _restoredOptions,
}) => {
  // On one filesystem the test would pass without a copy.
  const [dataDevice, data2Device] = await deviceIds(harness.container, ["/data", "/data2"]);
  expect(
    data2Device,
    "/data and /data2 report the same device, so this move would not cross filesystems",
  ).not.toBe(dataDevice);

  // After a restart of the container /data2 belongs to root.
  await harness.container.exec(["chown", "cove:cove", "/data2"], { user: "root" });

  const video = await seedVideo(harness);
  const originalPath = video.files[0].path;
  const contentBefore = await sha256(harness.container, originalPath);
  const title = `Cross Device ${Date.now()}`;
  const titled = await api.put(`/api/videos/${video.id}`, { Title: title });
  expect(titled.ok, `setting the title returned ${titled.status}: ${titled.text}`).toBe(true);

  const put = await api.put(
    `/api/extensions/${EXTENSION_ID}/data/options`,
    JSON.stringify({ FilenameTemplate: "$title", FolderRoot: "/data2" }),
  );
  expect(put.ok).toBe(true);

  await renameVideos(api, [video.id]);

  const expectedPath = `/data2/${title}.mp4`;
  await assertLandedAt({
    api,
    container: harness.container,
    route: "videos",
    id: video.id,
    expectedPath,
    originalPath,
  });
  expect(await sha256(harness.container, expectedPath)).toBe(contentBefore);
});
