import { test, expect, seedVideo } from "../lib/renamer-fixtures.mjs";
import { RenamerSettingsPage } from "../lib/pages/renamer-settings-page.mjs";
import { VideoDetailPage } from "../lib/pages/video-detail-page.mjs";
import { VideosPage } from "../lib/pages/videos-page.mjs";
import { assertRenamedTo } from "../lib/rename-assertions.mjs";

test("enabling Auto-rename on update and editing a title through the UI renames the file automatically", async ({
  page,
  harness,
  baseUrl,
  api,
  restoredOptions: _restoredOptions,
}) => {
  const settingsPage = new RenamerSettingsPage(page, baseUrl);
  await settingsPage.goto();
  await settingsPage.enableAutoRenameOnUpdate();
  await settingsPage.setFilenameTemplate("$title");
  await settingsPage.save();

  const video = await seedVideo(harness);
  const originalPath = video.files[0].path;

  const title = "Auto Rename Test Title";
  const detailPage = new VideoDetailPage(page, baseUrl);
  await detailPage.goto(video.id);
  await detailPage.openEditTab();
  await detailPage.setTitle(title);

  await assertRenamedTo({
    api,
    container: harness.container,
    videoId: video.id,
    expectedBasename: `${title}.mp4`,
    originalPath,
  });
  const afterEdit = await api.get(`/api/videos/${video.id}`).then((r) => r.json);
  expect(afterEdit.title).toBe(title);

  // Cove labels a card with the title once there is one.
  const videos = new VideosPage(page, baseUrl);
  await videos.goto();
  await expect(
    page.getByRole("link", { name: `Open video ${title}` }),
    "the grid did not show the edited video",
  ).toHaveCount(1);
});
