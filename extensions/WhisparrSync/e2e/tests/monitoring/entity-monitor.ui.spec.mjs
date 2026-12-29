// @ts-check
// The Whisparr control on a studio's page. Its own requests are answered here, so no Whisparr is
// started.
import { randomUUID } from "node:crypto";

import { expect } from "@cove-extensions/e2e";
import { visit } from "@cove-extensions/e2e/visit";

import {
  monitoringView,
  SETUP_READY,
} from "../../../src/WhisparrSync.Ui/src/common/lib/testAnswers.ts";
import {
  SCOPE_FUTURE_SCENES,
  WAITING_FOR_WHISPARR,
} from "../../../src/WhisparrSync.Ui/src/common/ui/copy.ts";
import {
  whisparrMonitoredName,
  WHISPARR_IN_WHISPARR_NOT_MONITORED,
} from "../../../src/WhisparrSync.Ui/src/monitoring/monitoringCopy.ts";
import { confirmAction } from "../../lib/page-steps.mjs";
import { answerRoute } from "../../lib/scripted-routes.mjs";
import { seedCoveStudio, test } from "../../lib/whisparr-sync-fixtures.mjs";

const FUTURE_SCENES = monitoringView({ monitored: true, scope: "futureScenes" });

/** @param {import("@cove-extensions/e2e").Page} page */
const controls = (page) => ({
  unmonitored: page.getByRole("button", { name: WHISPARR_IN_WHISPARR_NOT_MONITORED, exact: true }),
  monitored: page.getByRole("button", {
    name: whisparrMonitoredName("futureScenes"),
    exact: true,
  }),
  waiting: page.getByText(WAITING_FOR_WHISPARR, { exact: true }),
});

/**
 * Answers the studio's reads as unmonitored until `answer` lets its change through.
 *
 * @param {import("@cove-extensions/e2e").Page} page
 * @param {{ id: number }} studio
 */
async function holdTheChange(page, { id }) {
  /** @type {PromiseWithResolvers<void>} */
  const isDue = Promise.withResolvers();
  let answered = false;
  await answerRoute(page, "GET", "setup", () => SETUP_READY);
  await answerRoute(page, "GET", `entity/studio/${String(id)}/monitoring`, () =>
    answered ? FUTURE_SCENES : monitoringView(),
  );
  await answerRoute(page, "POST", `entity/studio/${String(id)}/monitor`, async () => {
    await isDue.promise;
    answered = true;
    return FUTURE_SCENES;
  });
  return {
    answer: async () => {
      const response = page.waitForResponse((one) => one.url().endsWith("/monitor"));
      isDue.resolve();
      await response;
    },
  };
}

/** @param {import("@cove-extensions/e2e").Page} page */
async function monitorNewReleases(page) {
  await controls(page).unmonitored.click();
  await page.getByRole("menuitem", { name: SCOPE_FUTURE_SCENES, exact: true }).click();
  await confirmAction(page, SCOPE_FUTURE_SCENES);
}

test("a press still in flight is not shown on the next studio, and the first studio is read again once it is answered", async ({
  page,
  baseUrl,
  api,
}) => {
  const run = randomUUID().slice(0, 8);
  const second = await seedCoveStudio(api, { name: `Second ${run}` });
  const first = await seedCoveStudio(api, { name: `First ${run}`, parentId: second.id });
  const change = await holdTheChange(page, first);
  await answerRoute(page, "GET", `entity/studio/${String(second.id)}/monitoring`, () =>
    monitoringView(),
  );
  const { unmonitored, monitored, waiting } = controls(page);

  await visit(page, `${baseUrl}/studio/${String(first.id)}`, unmonitored, "the first studio");
  await monitorNewReleases(page);
  await expect(waiting.first()).toBeVisible();

  await page.getByRole("link", { name: `Part of ${second.name}`, exact: true }).click();
  await expect(page.getByRole("heading", { name: second.name })).toBeVisible();
  await expect(unmonitored).toBeEnabled();
  await expect(waiting).toHaveCount(0);

  await change.answer();

  await page.goBack();
  await expect(page.getByRole("heading", { name: first.name })).toBeVisible();
  await expect(monitored).toBeVisible();
});

test("the logo turns while a change runs, and a monitored studio has a bookmark on it", async ({
  page,
  baseUrl,
  api,
}) => {
  const studio = await seedCoveStudio(api, { name: `Studio ${randomUUID().slice(0, 8)}` });
  const change = await holdTheChange(page, studio);
  const { unmonitored, monitored } = controls(page);
  const bookmark = (/** @type {import("@cove-extensions/e2e").Locator} */ control) =>
    control.locator("svg.lucide-bookmark");
  // A class can be present and still have no style, because Cove's stylesheet holds only the classes
  // that Cove itself uses.
  const turns = (/** @type {import("@cove-extensions/e2e").Locator} */ control) =>
    control.evaluate((element) =>
      element.getAnimations({ subtree: true }).some((one) => one instanceof CSSAnimation),
    );

  await visit(page, `${baseUrl}/studio/${String(studio.id)}`, unmonitored, "the studio");
  await expect(bookmark(unmonitored)).toHaveCount(0);
  expect(await turns(unmonitored), "the logo turns with no change running").toBe(false);

  await monitorNewReleases(page);
  await expect.poll(() => turns(unmonitored), "the logo stands still in a change").toBe(true);

  await change.answer();
  await expect(bookmark(monitored)).toBeVisible();
  await expect.poll(() => turns(monitored), "the logo turns after the change").toBe(false);
});
