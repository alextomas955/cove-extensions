// @ts-check
// What the scene tab takes from the Cove page around it: the colours of the theme Cove injects at
// runtime, and the change to another video. The tab's own requests are answered here, so no Whisparr
// is started.
import { randomUUID } from "node:crypto";

import {
  sceneDetail,
  SETUP_READY,
} from "../../../src/WhisparrSync.Ui/src/common/lib/testAnswers.ts";
import {
  VERB_LABEL,
  WAITING_FOR_WHISPARR,
} from "../../../src/WhisparrSync.Ui/src/common/ui/copy.ts";
import { whisparrTab } from "../../lib/page-steps.mjs";
import { answerRoute } from "../../lib/scripted-routes.mjs";
import { hostDetailTabs, visit } from "../../lib/steps.mjs";
import { expect, seedCoveStudio, seedCoveVideo, test } from "../../lib/whisparr-sync-fixtures.mjs";

// Cove's built-in theme ids, and the key Cove reads the chosen one from before any account setting.
const THEMES = ["default", "light"];
const THEME_STORAGE_KEY = "cove-active-theme";

// WCAG 2.2 AA for text below 18.66px bold or 24px regular.
const AA_TEXT_CONTRAST = 4.5;

/**
 * The contrast of `element`'s text against its own fill, which the premise needs to be opaque.
 *
 * @param {Element} element
 */
function textContrast(element) {
  const canvas = document.createElement("canvas");
  canvas.width = 1;
  canvas.height = 1;
  const context = /** @type {CanvasRenderingContext2D} */ (
    canvas.getContext("2d", { willReadFrequently: true })
  );
  // Any CSS colour, oklab and color-mix included, read back as sRGB channels and alpha.
  /** @param {string} color */
  const channels = (color) => {
    context.clearRect(0, 0, 1, 1);
    context.fillStyle = color;
    context.fillRect(0, 0, 1, 1);
    return [...context.getImageData(0, 0, 1, 1).data];
  };
  /** @param {number[]} channels */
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
    await answerRoute(page, "GET", "setup", () => SETUP_READY);
    await answerRoute(page, "GET", `scene/${String(video.id)}`, () =>
      sceneDetail({ state: "unmonitored" }),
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

// Cove keeps the video page mounted when it moves on in the list the video was opened from.
test("the next video shows nothing of a press that still waits for its answer", async ({
  page,
  baseUrl,
  api,
}) => {
  const studio = await seedCoveStudio(api, { name: `Studio ${randomUUID().slice(0, 8)}` });
  /** @type {PromiseWithResolvers<{refusal: "instanceRefused", searchIsWithWhisparr: false, goneQualityProfile: null, libraryPath: null}>} */
  const answer = Promise.withResolvers();
  await answerRoute(page, "GET", "setup", () => SETUP_READY);
  for (const title of ["One video", "Another video"]) {
    const { id } = await seedCoveVideo(api, { title, studioId: studio.id });
    await answerRoute(page, "GET", `scene/${String(id)}`, () => sceneDetail());
    await answerRoute(page, "POST", `scene/${String(id)}/monitor`, () => answer.promise);
  }
  const openVideo = page.getByRole("link", { name: /^Open video / }).first();
  await visit(
    page,
    baseUrl,
    `/studio/${String(studio.id)}?tab=videos`,
    openVideo,
    "the studio's Videos tab",
  );
  const monitor = page.getByRole("button", { name: VERB_LABEL.monitor, exact: true });
  const waiting = page.getByRole("button", {
    name: `${VERB_LABEL.monitor}. ${WAITING_FOR_WHISPARR}`,
    exact: true,
  });

  await openVideo.press("Enter");
  await whisparrTab(page).click();
  await monitor.click();
  await expect(waiting).toBeVisible();
  const first = new URL(page.url()).pathname;

  await page.keyboard.press("]");
  await expect(page).toHaveURL((url) => url.pathname !== first);
  await whisparrTab(page).click();
  await expect(monitor).toBeEnabled();
  await expect(waiting).toHaveCount(0);

  const answered = page.waitForResponse((response) => response.url().endsWith("/monitor"));
  answer.resolve({
    refusal: "instanceRefused",
    searchIsWithWhisparr: false,
    goneQualityProfile: null,
    libraryPath: null,
  });
  await answered;
  await expect(monitor).toBeEnabled();
  await expect(page.getByText(/^Whisparr refused the change/)).toHaveCount(0);
});
