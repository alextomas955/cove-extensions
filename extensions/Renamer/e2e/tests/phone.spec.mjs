// Only a real browser lays a page out, wraps a name and scrolls.
import { test, expect, seedVideo, ROUTE } from "../lib/renamer-fixtures.mjs";
import { renameVideos } from "../lib/job-steps.mjs";
import { RenamerSettingsPage } from "../lib/pages/renamer-settings-page.mjs";
import { VideosPage } from "../lib/pages/videos-page.mjs";

const SMALL_PHONE = { width: 320, height: 568 };
const PHONE_ON_ITS_SIDE = { width: 780, height: 390 };

// More than the list draws at once, so that the last one is drawn only after a scroll.
const VIDEOS = 24;

/** The text of every element under `root` that is cut, or that passes the side of the screen or of a box that hides it. */
const textOutOfReach = (root) =>
  root.evaluate((top) =>
    [...top.querySelectorAll("*")]
      .filter((el) => {
        const box = el.getBoundingClientRect();
        if (box.width === 0 || getComputedStyle(el).position === "absolute") return false;
        const style = getComputedStyle(el);
        const cut = style.textOverflow === "ellipsis" && el.scrollWidth > el.clientWidth;
        let edge = document.documentElement.clientWidth;
        for (let parent = el.parentElement; parent; parent = parent.parentElement) {
          if (getComputedStyle(parent).overflowX !== "visible") {
            edge = Math.min(edge, parent.getBoundingClientRect().right);
          }
        }
        return cut || box.left < 0 || Math.floor(box.right) > Math.ceil(edge);
      })
      .map((el) => el.textContent.trim().slice(0, 80)),
  );

for (const screen of [SMALL_PHONE, PHONE_ON_ITS_SIDE]) {
  test(`at ${screen.width} x ${screen.height} each dry-run row can be read in full and the buttons stay in view`, async ({
    page,
    harness,
    baseUrl,
    api,
    restoredOptions: _restoredOptions,
  }) => {
    const stamp = String(Date.now());
    const folder = "Northwind Films/Documentaries";
    const longTitle = `A documentary about the lighthouses of the northern coast and their keepers ${stamp}`;
    for (let i = 1; i <= VIDEOS; i++) {
      const video = await seedVideo(harness);
      const Title = i === 1 ? longTitle : `Harbour Lights ${i} ${stamp}`;
      const titled = await api.put(`/api/videos/${video.id}`, { Title });
      expect(titled.ok, titled.text).toBe(true);
    }
    const saved = await api.put(
      `${ROUTE}/data/options`,
      JSON.stringify({ FilenameTemplate: "$title", FolderTemplate: folder }),
    );
    expect(saved.ok, saved.text).toBe(true);

    await page.setViewportSize(screen);
    const settings = new RenamerSettingsPage(page, baseUrl);
    await settings.goto();
    await settings.openDryRun();
    const dialog = settings.dryRunDialog;

    // The buttons are in view before any scroll.
    await expect(settings.dryRunRenameButton).toBeEnabled();
    await expect(settings.dryRunRenameButton).toBeInViewport({ ratio: 1 });
    await expect(dialog.getByRole("button", { name: "Close" })).toBeInViewport({ ratio: 1 });
    await expect(dialog.getByRole("heading", { name: "Dry run" })).toBeInViewport({ ratio: 1 });

    await dialog.getByRole("textbox", { name: "Filter the dry-run rows" }).fill(longTitle);
    const longName = dialog.getByText(`${longTitle}.mp4`);
    await expect(longName).toBeVisible();
    await longName.scrollIntoViewIfNeeded();
    await expect(longName).toBeInViewport({ ratio: 1 });
    await expect(dialog.getByText(folder)).toHaveCount(1);
    expect(await textOutOfReach(dialog)).toEqual([]);

    // The last row is reached by scrolling, and stands right above the count.
    await dialog.getByRole("textbox", { name: "Filter the dry-run rows" }).fill(stamp);
    const count = dialog.getByText(`All ${VIDEOS} matching rows`);
    await expect(async () => {
      await count.scrollIntoViewIfNeeded();
      await expect(dialog.getByText(`Harbour Lights ${VIDEOS} ${stamp}.mp4`)).toBeInViewport({
        ratio: 1,
        timeout: 1000,
      });
    }).toPass();
    expect(await textOutOfReach(dialog)).toEqual([]);
    await expect(settings.dryRunRenameButton).toBeInViewport({ ratio: 1 });
  });
}

test("on a small phone the Rename selected question can be read in full and its buttons stay in view", async ({
  page,
  harness,
  baseUrl,
  api,
  restoredOptions: _restoredOptions,
}) => {
  const stamp = String(Date.now());
  const Title = `A documentary about the lighthouses of the northern coast and their keepers ${stamp}`;
  const video = await seedVideo(harness);
  const titled = await api.put(`/api/videos/${video.id}`, { Title });
  expect(titled.ok, titled.text).toBe(true);

  await page.setViewportSize(SMALL_PHONE);
  const videosPage = new VideosPage(page, baseUrl);
  await videosPage.goto({ search: stamp });
  await videosPage.selectFirstCards(1);
  const dialog = await videosPage.openRenameDialog();

  for (const name of ["Cancel", "Rename"]) {
    const button = dialog.getByRole("button", { name, exact: true });
    await expect(button).toBeInViewport({ ratio: 1 });
    expect((await button.boundingBox()).height, name).toBeGreaterThanOrEqual(44);
  }
  await expect(dialog.getByText(Title)).toBeInViewport({ ratio: 1 });
  expect(await textOutOfReach(dialog)).toEqual([]);
});

test("on a small phone every rule on the settings page fits the screen", async ({
  page,
  harness,
  baseUrl,
  api,
  restoredOptions: _restoredOptions,
}) => {
  const studio = await api.post("/api/studios", { Name: `Northwind Films ${Date.now()}` });
  expect(studio.ok, studio.text).toBe(true);
  const destination = { Root: "", Template: "Northwind/$year" };
  const video = await seedVideo(harness);
  const titled = await api.put(`/api/videos/${video.id}`, {
    Title: `Harbour Lights ${Date.now()}`,
  });
  expect(titled.ok, titled.text).toBe(true);
  const saved = await api.put(
    `${ROUTE}/data/options`,
    JSON.stringify({
      // Each of these tokens shows its own settings.
      FilenameTemplate: "$title{ $performers}{ $tags}{ $date}{ $duration}",
      StudioDestinations: { [studio.json.id]: destination },
      PathDestinations: [{ Pattern: "/data/incoming", IsRegex: false, Destination: destination }],
      Kinds: { video: { Enabled: true, Destination: destination } },
      DropOrder: ["parentStudio"],
      Articles: ["TheLongestArticleThatHasNoSpaceInIt"],
      Performers: { GenderOrder: ["TransgenderFemale"] },
    }),
  );
  expect(saved.ok, saved.text).toBe(true);
  // So that the page offers an undo.
  await renameVideos(api, [video.id]);

  await page.setViewportSize(SMALL_PHONE);
  const settings = new RenamerSettingsPage(page, baseUrl);
  await settings.goto();

  await expect(settings.undoLastRenameButton).toBeVisible();
  // Cove's list of the settings pages stays closed.
  const closedSections = page
    .locator("main")
    .getByRole("button", { expanded: false })
    .filter({ hasNotText: /^Settings/ });
  while ((await closedSections.count()) > 0) await closedSections.first().click();
  for (const chip of ["parentStudio", "Transgender female"]) {
    await expect(page.getByRole("button", { name: `Remove ${chip}` })).toBeVisible();
  }
  const templates = page.getByRole("textbox", { name: /folder template/i });
  await expect(templates).not.toHaveCount(0);
  for (const template of await templates.all()) {
    const shown = await template.evaluate((input) => input.scrollWidth <= input.clientWidth);
    expect(shown, `"${await template.inputValue()}" is cut in its field`).toBe(true);
  }
  for (const button of await page
    .locator("main")
    .getByRole("button", {
      name: /^(Move|Remove) |^(Dry run|Exclude|Own folder|Undo last rename)$/,
    })
    .all()) {
    const { width, height } = await button.boundingBox();
    expect(Math.min(width, height), await button.textContent()).toBeGreaterThanOrEqual(44);
  }
  expect(await textOutOfReach(page.locator("main"))).toEqual([]);
});
