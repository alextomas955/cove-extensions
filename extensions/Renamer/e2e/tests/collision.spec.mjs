// No-clobber collision handling against the released host: its Postgres unique index and the file
// rows its own routes return.
//
// A target-name collision does not skip the second item. It auto-suffixes it through
// DuplicateSuffixFormat, default " ({n})", so both items end up renamed. `SkipCollision` exists as
// a status but is not what a plain duplicate-title collision produces.
//
// It saves a global "$title" filename template, so it takes `restoredOptions`.
// `@smoke` - part of the selection core-paths.spec.mjs explains.
import { test, expect, seedVideo, ROUTE } from "../lib/renamer-fixtures.mjs";
import { renameVideos } from "../lib/job-steps.mjs";
import { assertRenamedTo, fileExists } from "../lib/rename-assertions.mjs";

test(
  "renaming two items to the same computed target name auto-suffixes rather than clobbering",
  { tag: "@smoke" },
  async ({ harness, api, restoredOptions: _restoredOptions }) => {
    const container = harness.container;

    // A "$title"-only template makes both items' computed target basename exactly "<title>.mp4",
    // so the auto-suffixed second name can be asserted exactly.
    const setTemplate = await api.put(
      `${ROUTE}/data/options`,
      JSON.stringify({ FilenameTemplate: "$title" }),
    );
    expect(setTemplate.ok).toBe(true);

    const first = await seedVideo(harness, {
      destName: `collision-a-${Date.now()}.mp4`,
    });
    const second = await seedVideo(harness, {
      destName: `collision-b-${Date.now()}.mp4`,
    });

    // FilenameAsTitle defaults to true, so without an explicit Title each item's $title falls back
    // to its own distinct source basename and no collision occurs.
    const sharedTitle = `Collision Test ${Date.now()}`;
    for (const video of [first, second]) {
      const update = await api.put(`/api/videos/${video.id}`, { Title: sharedTitle });
      expect(update.ok).toBe(true);
    }

    await renameVideos(api, [first.id]);

    const firstNewPath = await assertRenamedTo({
      api,
      container,
      videoId: first.id,
      expectedBasename: `${sharedTitle}.mp4`,
      originalPath: first.files[0].path,
    });

    // /preview stays read-only whatever it reports, which the stored path below checks.
    const preview = await api.post(`${ROUTE}/preview`, {
      EntityType: "video",
      EntityIds: [second.id],
    });
    expect(preview.status).toBe(200);
    expect(preview.json.items[0].suffixed).toBe(true);
    expect(preview.json.items[0].newFullPath).not.toBe(firstNewPath);

    const afterPreview = await api.get(`/api/videos/${second.id}`);
    expect(afterPreview.json.files[0].path).toBe(second.files[0].path); // preview touched nothing

    await renameVideos(api, [second.id]);
    await assertRenamedTo({
      api,
      container,
      videoId: second.id,
      expectedBasename: `${sharedTitle} (1).mp4`,
      originalPath: second.files[0].path,
    });

    // Both renamed files on disk is what says the second never overwrote the first.
    expect(
      await fileExists(container, firstNewPath),
      `First item's renamed file ${firstNewPath} is missing - clobbered`,
    ).toBe(true);
  },
);

// One request runs its items at the same time, which the two separate jobs above never do.
test("items with one title in one request are all renamed, each to its own number", async ({
  harness,
  api,
  restoredOptions: _restoredOptions,
}) => {
  const container = harness.container;
  const setTemplate = await api.put(
    `${ROUTE}/data/options`,
    JSON.stringify({ FilenameTemplate: "$title" }),
  );
  expect(setTemplate.ok).toBe(true);

  const title = `Same Request ${Date.now()}`;
  const names = [`${title}.mp4`, ...[1, 2, 3, 4, 5].map((n) => `${title} (${n}).mp4`)];
  const videos = [];
  for (const index of names.keys()) {
    const video = await seedVideo(harness, {
      destName: `same-request-${index}-${Date.now()}.mp4`,
    });
    expect((await api.put(`/api/videos/${video.id}`, { Title: title })).ok).toBe(true);
    videos.push(video);
  }
  const ids = videos.map((v) => v.id);

  // The confirmation is worded from this answer, so it has to name what the rename then does.
  const preview = await api.post(`${ROUTE}/preview`, { EntityType: "video", EntityIds: ids });
  expect(preview.json.items.map((item) => item.newBasename)).toEqual(names);

  await renameVideos(api, ids);

  for (const [index, video] of videos.entries()) {
    await assertRenamedTo({
      api,
      container,
      videoId: video.id,
      expectedBasename: names[index],
      originalPath: video.files[0].path,
    });
  }
});
