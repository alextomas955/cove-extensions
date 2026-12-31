// @ts-check
// What the scene tab takes from the Cove page around it: the colours of the theme Cove injects at
// runtime, the width it leaves for a long name, and the queue that puts another video under the open
// tab. The tab's own requests are answered here, so no Whisparr is started.
import { randomUUID } from "node:crypto";

import { expect } from "@cove-extensions/e2e";
import { visit } from "@cove-extensions/e2e/visit";

import {
  sceneActionResult,
  removalResult,
  sceneDetail,
  sceneDownload,
  SETUP_READY,
} from "../../../src/WhisparrSync.Ui/src/common/lib/testAnswers.ts";
import {
  VERB_LABEL,
  WAITING_FOR_WHISPARR,
} from "../../../src/WhisparrSync.Ui/src/common/ui/copy.ts";
import { hostDetailTabs, whisparrTab } from "../../lib/page-steps.mjs";
import { sceneProfileControl } from "../../../src/WhisparrSync.Ui/src/scene/sceneCopy.ts";
import { answerRoute } from "../../lib/scripted-routes.mjs";
import { seedCoveVideo, test } from "../../lib/whisparr-sync-fixtures.mjs";

// Cove's built-in theme ids, and the key Cove reads the chosen one from before any account setting.
const THEMES = ["default", "light"];
const THEME_STORAGE_KEY = "cove-active-theme";

// WCAG 2.2 AA for text below 18.66px bold or 24px regular.
const AA_TEXT_CONTRAST = 4.5;

const LONG_PROFILE_NAME =
  "A quality profile a reader named at length, far wider than the narrowest page offered";
const LONG_CUTOFF_NAME =
  "A quality group a reader named at length, far wider than the narrowest page offered";

const NARROW_VIEWPORT = { width: 360, height: 740 };

/**
 * The contrast of `element`'s text against what is painted behind it: its own fill, over the fills
 * of the elements around it where that fill lets them through.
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
  // Any CSS colour, oklab and color-mix included, is painted over the last one and read as sRGB.
  /** @param {string} color */
  const painted = (color) => {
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
  /** @type {Element[]} */
  const layers = [];
  for (let layer = /** @type {Element | null} */ (element); layer; layer = layer.parentElement) {
    layers.unshift(layer);
  }
  /** @type {number[]} */
  let fill = [];
  for (const layer of layers) fill = painted(getComputedStyle(layer).backgroundColor);
  const text = painted(getComputedStyle(element).color);
  const [lighter, darker] = [luminance(text), luminance(fill)].sort((a, b) => b - a);
  return (lighter + 0.05) / (darker + 0.05);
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
      `${baseUrl}/video/${String(video.id)}`,
      hostDetailTabs(page),
      "the video page",
    );
    const scheme = expect(page.locator("html"));
    await (theme === "light" ? scheme : scheme.not).toHaveAttribute("data-color-scheme", "light");
    await whisparrTab(page).click();
    const chip = page.getByText("Unmonitored", { exact: true });
    await expect(chip).toBeVisible();

    expect(await chip.evaluate(textContrast)).toBeGreaterThanOrEqual(AA_TEXT_CONTRAST);
  });
}

test("a long name truncates inside the sidebar on a narrow page", async ({
  page,
  baseUrl,
  api,
}) => {
  const video = await seedCoveVideo(api, { title: `Scene ${randomUUID().slice(0, 8)}` });
  await answerRoute(page, "GET", "setup", () => SETUP_READY);
  await answerRoute(page, "GET", `scene/${String(video.id)}`, () =>
    sceneDetail({ qualityProfileName: LONG_PROFILE_NAME, cutoffName: LONG_CUTOFF_NAME }),
  );

  await page.setViewportSize(NARROW_VIEWPORT);
  await visit(page, `${baseUrl}/video/${String(video.id)}`, hostDetailTabs(page), "the video page");
  await whisparrTab(page).click();

  // The profile is a button, which cuts the text inside it.
  const drawn = [
    {
      name: LONG_PROFILE_NAME,
      value: page
        .getByRole("button", { name: sceneProfileControl(LONG_PROFILE_NAME), exact: true })
        .getByText(LONG_PROFILE_NAME, { exact: true }),
    },
    { name: LONG_CUTOFF_NAME, value: page.getByTitle(LONG_CUTOFF_NAME, { exact: true }) },
  ];
  const sidebar = page.getByTestId("media-detail-layout-sidebar");
  /** @param {import("@cove-extensions/e2e").Locator} part */
  const rightEdge = (part) => part.evaluate((element) => element.getBoundingClientRect().right);
  for (const { name, value } of drawn) {
    await expect(value).toHaveText(name);
    expect(
      await value.evaluate((element) => element.scrollWidth > element.clientWidth),
      `"${name}" is not cut`,
    ).toBe(true);
    expect(await rightEdge(value), `"${name}" goes past the sidebar`).toBeLessThanOrEqual(
      await rightEdge(sidebar),
    );
  }
});

test("Whisparr's reason with a long path wraps inside the notice on a narrow page", async ({
  page,
  baseUrl,
  api,
}) => {
  const reason = `Access to the path '/media/${"a-folder-named-at-length-".repeat(8)}' is denied.`;
  const video = await seedCoveVideo(api, { title: `Scene ${randomUUID().slice(0, 8)}` });
  await answerRoute(page, "GET", "setup", () => SETUP_READY);
  await answerRoute(page, "GET", `scene/${String(video.id)}`, () =>
    sceneDetail({
      state: "monitored",
      downloads: [
        {
          stage: "importBlocked",
          percent: null,
          reason,
          canBeRemoved: false,
          needsADecision: true,
        },
      ],
    }),
  );

  await page.setViewportSize(NARROW_VIEWPORT);
  await visit(page, `${baseUrl}/video/${String(video.id)}`, hostDetailTabs(page), "the video page");
  await whisparrTab(page).click();

  const notice = page.getByRole("region", { name: "Unable to import automatically", exact: true });
  await expect(notice).toContainText(`Whisparr's reason: ${reason}`);
  expect(await notice.evaluate((element) => element.scrollWidth - element.clientWidth)).toBe(0);
});

test("Remove download asks and answers inside a narrow page, and a key press after it starts nothing", async ({
  page,
  baseUrl,
  api,
}) => {
  const video = await seedCoveVideo(api, { title: `Scene ${randomUUID().slice(0, 8)}` });
  /** @type {string[]} */
  const sent = [];
  page.on("request", (request) => {
    if (request.method() === "POST" && request.url().includes(`/scene/${String(video.id)}/`)) {
      sent.push(request.url().split("/").at(-1) ?? "");
    }
  });
  await answerRoute(page, "GET", "setup", () => SETUP_READY);
  await answerRoute(page, "GET", `scene/${String(video.id)}`, () =>
    sceneDetail(sent.length === 0 ? { state: "monitored", downloads: [sceneDownload()] } : {}),
  );
  await answerRoute(page, "POST", `scene/${String(video.id)}/remove-download`, () =>
    removalResult(),
  );

  await page.setViewportSize(NARROW_VIEWPORT);
  await visit(page, `${baseUrl}/video/${String(video.id)}`, hostDetailTabs(page), "the video page");
  await whisparrTab(page).click();
  await page.getByRole("button", { name: "Remove download", exact: true }).click();

  const dialog = page.getByRole("dialog", { name: "Remove download", exact: true });
  const confirm = dialog.getByRole("button", { name: "Remove download", exact: true });
  await expect(confirm).toBeInViewport({ ratio: 1 });
  expect(await dialog.evaluate((element) => element.scrollWidth - element.clientWidth)).toBe(0);
  await confirm.press("Enter");

  await expect(page.getByText("Download removed. The scene is not monitored.")).toBeVisible();
  await expect(page.getByRole("button", { name: "Monitor", exact: true })).toBeVisible();
  await page.keyboard.press("Enter");
  expect(sent).toEqual(["remove-download"]);
});

// Cove keeps the tab open and gives it another video, so nothing of the page is built again.
test("a press still in flight is not shown on the next video, and the first video is read again once it is answered", async ({
  page,
  baseUrl,
  api,
}) => {
  const run = randomUUID().slice(0, 8);
  const first = await seedCoveVideo(api, { title: `First ${run}` });
  const second = await seedCoveVideo(api, { title: `Second ${run}` });
  /** @type {PromiseWithResolvers<void>} */
  const answerIsDue = Promise.withResolvers();
  let answered = false;

  await answerRoute(page, "GET", "setup", () => SETUP_READY);
  await answerRoute(page, "GET", `scene/${String(first.id)}`, () =>
    sceneDetail({ state: answered ? "monitored" : "unmonitored" }),
  );
  await answerRoute(page, "GET", `scene/${String(second.id)}`, () =>
    sceneDetail({ state: "unmonitored" }),
  );
  await answerRoute(page, "POST", `scene/${String(first.id)}/monitor`, async () => {
    await answerIsDue.promise;
    answered = true;
    return sceneActionResult();
  });

  // A video opened from the list gets a queue of the videos listed with it.
  const card = page.getByRole("link", { name: `Open video ${first.title}`, exact: true });
  await visit(page, `${baseUrl}/videos?q=${run}`, card.first(), "the videos page");
  await card.first().click();
  await whisparrTab(page).click();
  const monitor = page.getByRole("button", { name: VERB_LABEL.monitor, exact: true });
  const waiting = page.getByText(WAITING_FOR_WHISPARR, { exact: true });
  await monitor.click();
  await expect(waiting).toBeVisible();

  await page.getByTitle("Show selected queue", { exact: true }).click();
  await page.getByRole("button", { name: second.title }).click();
  await expect(page).toHaveURL((url) => url.pathname === `/video/${String(second.id)}`);
  await expect(monitor).toBeEnabled();
  await expect(waiting).toHaveCount(0);

  const answer = page.waitForResponse((response) => response.url().endsWith("/monitor"));
  answerIsDue.resolve();
  await answer;

  await page.getByRole("button", { name: first.title }).click();
  await expect(page).toHaveURL((url) => url.pathname === `/video/${String(first.id)}`);
  await expect(page.getByText("Monitored", { exact: true })).toBeVisible();
});
