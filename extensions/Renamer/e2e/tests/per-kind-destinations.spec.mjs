// All three settings in one run, because a setting that also changed another kind would pass a test of one
// kind.
import { isolatedHarnessFixtures } from "@cove-extensions/e2e";
import { seedImage, seedText } from "@cove-extensions/e2e/seed-media";
import { test as base, expect, seedVideo, RENAMER_EXTENSION } from "../lib/renamer-fixtures.mjs";
import { assertLandedAt, fileExists } from "../lib/rename-assertions.mjs";
import { RenamerSettingsPage } from "../lib/pages/renamer-settings-page.mjs";

// "Rename all files" would also rename the videos of other tests.
const test = base.extend(isolatedHarnessFixtures(RENAMER_EXTENSION));

/** Also true for a run that did not start, so check the kinds that moved first. */
async function assertUntouched({ api, container, route, id, path }) {
  const res = await api.get(`/api/${route}/${id}`);
  expect(res.ok, `GET /api/${route}/${id} failed (${res.status}): ${res.text}`).toBe(true);
  expect(res.json.files[0].path, `${route} ${id} should not have been renamed`).toBe(path);
  expect(await fileExists(container, path), `Excluded file "${path}" is missing from disk`).toBe(
    true,
  );
}

test("one run honors a kind's own folder, an excluded kind and a kind on the default, and the buttons swap them for the next run", async ({
  page,
  isolatedHarness,
  baseUrl,
  api,
}) => {
  const container = isolatedHarness.container;

  const [video, image, text] = await Promise.all([
    seedVideo(isolatedHarness, { destName: `kinds-a-${Date.now()}.mp4` }),
    seedImage(isolatedHarness, { destName: `kinds-b-${Date.now()}.png` }),
    seedText(isolatedHarness, { destName: `kinds-c-${Date.now()}.txt` }),
  ]);
  const original = {
    video: video.files[0].path,
    image: image.files[0].path,
    text: text.files[0].path,
  };

  const titles = { video: "Kind Video", image: "Kind Image", text: "Kind Text" };
  expect((await api.put(`/api/videos/${video.id}`, { Title: titles.video })).ok).toBe(true);
  expect((await api.put(`/api/images/${image.id}`, { Title: titles.image })).ok).toBe(true);
  expect((await api.put(`/api/texts/${text.id}`, { Title: titles.text })).ok).toBe(true);

  const settingsPage = new RenamerSettingsPage(page, baseUrl);
  await settingsPage.goto();
  await settingsPage.setFilenameTemplate("$title");
  await settingsPage.setFolderTemplate("everything-else");
  await settingsPage.setKindFolder("Videos", "own-videos");
  await settingsPage.excludeKind("Images");
  await settingsPage.save();
  await settingsPage.renameAll();

  const videoPath = `/data/own-videos/${titles.video}.mp4`;
  const textPath = `/data/everything-else/${titles.text}.txt`;
  await assertLandedAt({
    api,
    container,
    route: "videos",
    id: video.id,
    expectedPath: videoPath,
    originalPath: original.video,
  });
  await assertLandedAt({
    api,
    container,
    route: "texts",
    id: text.id,
    expectedPath: textPath,
    originalPath: original.text,
  });
  // Two kinds have moved by now, so the run has reached the images.
  await assertUntouched({ api, container, route: "images", id: image.id, path: original.image });

  await settingsPage.goto();
  await settingsPage.includeKind("Images");
  await settingsPage.setKindFolder("Images", "now-images");
  // Another folder, so that a run which ignores the exclusion moves the video.
  await settingsPage.setKindFolder("Videos", "videos-again");
  await settingsPage.excludeKind("Videos");
  await settingsPage.save();
  await settingsPage.renameAll();

  await assertLandedAt({
    api,
    container,
    route: "images",
    id: image.id,
    expectedPath: `/data/now-images/${titles.image}.png`,
    originalPath: original.image,
  });
  await assertUntouched({ api, container, route: "videos", id: video.id, path: videoPath });
});
