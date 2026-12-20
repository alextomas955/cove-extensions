// The colours the scene tab takes from the theme Cove injects at runtime. The tab's own reads are
// answered here, so no Whisparr is started.
import { randomUUID } from "node:crypto";

import { extensionRoute } from "../../lib/contract.mjs";
import { hostDetailTabs, visit } from "../../lib/steps.mjs";
import { expect, seedCoveVideo, test } from "../../lib/whisparr-sync-fixtures.mjs";

// Cove's built-in theme ids, and the key Cove reads the chosen one from before any account setting.
const THEMES = ["default", "light"];
const THEME_STORAGE_KEY = "cove-active-theme";

// WCAG 2.2 AA for text below 18.66px bold or 24px regular.
const AA_TEXT_CONTRAST = 4.5;

const whisparrTab = (page) => page.getByRole("tab", { name: "Whisparr", exact: true }).first();

/** The contrast of `element`'s text against its own fill, which the premise needs to be opaque. */
function textContrast(element) {
  const canvas = document.createElement("canvas");
  canvas.width = 1;
  canvas.height = 1;
  const context = canvas.getContext("2d", { willReadFrequently: true });
  // Any CSS colour, oklab and color-mix included, read back as sRGB channels and alpha.
  const channels = (color) => {
    context.clearRect(0, 0, 1, 1);
    context.fillStyle = color;
    context.fillRect(0, 0, 1, 1);
    return [...context.getImageData(0, 0, 1, 1).data];
  };
  const luminance = ([r, g, b]) =>
    [r, g, b]
      .map((value) => value / 255)
      .map((value) => (value <= 0.03928 ? value / 12.92 : ((value + 0.055) / 1.055) ** 2.4))
      .reduce((sum, value, index) => sum + value * [0.2126, 0.7152, 0.0722][index], 0);
  const style = getComputedStyle(element);
  const text = channels(style.color);
  const fill = channels(style.backgroundColor);
  const [lighter, darker] = [luminance(text), luminance(fill)].sort((a, b) => b - a);
  return { fillAlpha: fill[3], ratio: (lighter + 0.05) / (darker + 0.05) };
}

for (const theme of THEMES) {
  test(`the Unmonitored chip reads at AA contrast in the ${theme} theme`, async ({
    page,
    baseUrl,
    api,
  }) => {
    const video = await seedCoveVideo(api, { title: `Scene ${randomUUID().slice(0, 8)}` });
    await page.route(`**${extensionRoute("setup")}`, (route) =>
      route.fulfill({ json: { ready: true, checkedAtUtc: "2026-01-01T00:00:00Z", items: [] } }),
    );
    await page.route(`**${extensionRoute(`scene/${String(video.id)}`)}`, (route) =>
      route.fulfill({
        json: {
          refusal: "none",
          state: "unmonitored",
          qualityName: null,
          qualityProfileName: null,
          cutoffName: null,
          profileReadDidNotComplete: false,
          source: null,
          coveFileNotInWhisparr: false,
        },
      }),
    );
    await page.addInitScript(
      ([key, id]) => localStorage.setItem(key, id),
      [THEME_STORAGE_KEY, theme],
    );

    await visit(
      page,
      baseUrl,
      `/video/${String(video.id)}`,
      hostDetailTabs(page),
      "the video page",
    );
    const scheme = expect(page.locator("html"));
    await (theme === "light" ? scheme : scheme.not).toHaveAttribute("data-color-scheme", "light");
    await whisparrTab(page).click();
    const chip = page.getByText("Unmonitored", { exact: true });
    await expect(chip).toBeVisible();

    const { fillAlpha, ratio } = await chip.evaluate(textContrast);
    expect(fillAlpha, "the chip's fill is not opaque, so its own colour is not what is read").toBe(
      255,
    );
    expect(ratio).toBeGreaterThanOrEqual(AA_TEXT_CONTRAST);
  });
}
