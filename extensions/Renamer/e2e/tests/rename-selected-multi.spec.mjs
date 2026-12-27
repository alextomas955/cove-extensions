// The grid is opened on a search for this test's own titles, because Cove also holds the videos of earlier
// tests.
import { VideosPage } from "../lib/pages/videos-page.mjs";
import { test, expect, seedVideo, EXTENSION_ID } from "../lib/renamer-fixtures.mjs";
import { assertRenamedTo } from "../lib/rename-assertions.mjs";

// With two, "all" would look the same as "the first and the last".
const SELECTED = 3;

test(
  "a rename driven from the grid with several cards selected renames every one of them",
  { tag: "@smoke" },
  async ({ page, harness, baseUrl, api, restoredOptions: _restoredOptions }) => {
    const container = harness.container;

    const options = await api.put(
      `/api/extensions/${EXTENSION_ID}/data/options`,
      JSON.stringify({ FilenameTemplate: "$title [multi]" }),
    );
    expect(options.ok, `seeding the template returned ${options.status}: ${options.text}`).toBe(
      true,
    );

    const stamp = Date.now();
    const videos = [];
    for (let i = 0; i < SELECTED; i++) {
      videos.push(
        await seedVideo(harness, {
          destName: `multi-${stamp}-${i}.mp4`,
        }),
      );
    }

    // Cove gives a scanned video no title, and without one the rename skips it.
    for (const [i, video] of videos.entries()) {
      const update = await api.put(`/api/videos/${video.id}`, { Title: `Multi ${stamp} ${i}` });
      expect(update.ok, `setting the title returned ${update.status}: ${update.text}`).toBe(true);
    }

    const videosPage = new VideosPage(page, baseUrl);
    await videosPage.goto({ search: String(stamp) });

    // selectFirstCards selects only what is there, and the cards load after the page.
    await expect(videosPage.selectItemButtons).toHaveCount(SELECTED, { timeout: 15_000 });

    const selected = await videosPage.selectFirstCards(SELECTED);
    expect(
      selected,
      `asked for ${SELECTED} cards and the grid only had ${selected} to select - nothing below would be about multi-select`,
    ).toBe(SELECTED);

    // Cove disables the pressed button while the handler runs, which moves the focus off it.
    const dialog = await videosPage.openRenameDialog();
    await dialog.getByRole("button", { name: "Cancel" }).click();
    await expect(dialog).toBeHidden();
    await expect(videosPage.renameSelectedButton).toBeFocused();

    const message = await videosPage.renameSelected();

    // The dialog says "N selected items" only when every one of them changes.
    expect(
      message,
      `the confirm gate did not offer to rename all ${SELECTED} selected items`,
    ).toContain(`Rename ${SELECTED} selected items?`);

    for (const [i, video] of videos.entries()) {
      await assertRenamedTo({
        api,
        container,
        videoId: video.id,
        expectedBasename: `Multi ${stamp} ${i} [multi].mp4`,
        originalPath: video.files[0].path,
      });
    }
  },
);
