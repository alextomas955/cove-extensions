// A rename driven from the grid with more than one card selected must reach every selected item.
//
// The grid is opened on a search for this run's own titles, because Cove also holds the videos of the
// tests before it and the selection takes the first cards.
// `@smoke` - part of the selection core-paths.spec.mjs explains.
import { VideosPage } from "@cove-extensions/e2e/pages/videos-page";
import { test, expect, seedVideo, EXTENSION_ID } from "../lib/renamer-fixtures.mjs";
import { assertRenamedTo } from "../lib/rename-assertions.mjs";

// Three, not two: two cannot distinguish "renamed every selected item" from "renamed the first and
// the last", and one cannot distinguish multi-select from single-select at all.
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
        await seedVideo({
          container,
          baseUrl,
          destName: `multi-${stamp}-${i}.mp4`,
        }),
      );
    }

    // A title each, because Cove leaves a scanned item's Title null and the template above renders
    // $title behind a required-field gate. Without one every card is a gated skip, which reads as a
    // multi-select failure rather than as missing metadata.
    for (const [i, video] of videos.entries()) {
      const update = await api.put(`/api/videos/${video.id}`, { Title: `Multi ${stamp} ${i}` });
      expect(update.ok, `setting the title returned ${update.status}: ${update.text}`).toBe(true);
    }

    const videosPage = new VideosPage(page, baseUrl);
    await videosPage.goto({ search: String(stamp) });

    // selectFirstCards clamps to what is present when it counts, so without this the count below
    // races the grid's client-side fetch instead of testing multi-select.
    await expect(videosPage.selectItemButtons).toHaveCount(SELECTED, { timeout: 15_000 });

    const selected = await videosPage.selectFirstCards(SELECTED);
    // The clamp means a grid holding one card would otherwise let this spec pass having proved
    // nothing about multi-select.
    expect(
      selected,
      `asked for ${SELECTED} cards and the grid only had ${selected} to select - nothing below would be about multi-select`,
    ).toBe(SELECTED);

    const message = await videosPage.renameSelected();

    // The count the confirm gate quotes, not the example names it lists beneath it. The header
    // reads "N selected items" only when every selected item will change, so this also rules out a
    // partially-skipped batch reading as a full one.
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
