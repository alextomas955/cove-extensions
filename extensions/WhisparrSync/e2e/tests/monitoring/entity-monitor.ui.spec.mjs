// @ts-check
// The entity control where Cove goes from one studio's page to another's without loading the page
// again. The control's own requests are answered here, so no Whisparr is started.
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

/**
 * The colours the browser draws the control in, once it has faded to them. A class can be present and
 * still set no colour, because a later rule in Cove's stylesheet resets it.
 *
 * @param {import("@cove-extensions/e2e").Locator} control
 */
const drawnColours = (control) =>
  control.evaluate(async (element) => {
    await Promise.all(element.getAnimations().map((fade) => fade.finished));
    const { borderTopColor, backgroundColor } = getComputedStyle(element);
    return { border: borderTopColor, fill: backgroundColor };
  });

test("a press still in flight is not shown on the next studio, and the first studio is read again once it is answered", async ({
  page,
  baseUrl,
  api,
}) => {
  const run = randomUUID().slice(0, 8);
  const second = await seedCoveStudio(api, { name: `Second ${run}` });
  const first = await seedCoveStudio(api, { name: `First ${run}`, parentId: second.id });
  const monitored = monitoringView({ monitored: true, scope: "futureScenes" });
  /** @type {PromiseWithResolvers<void>} */
  const answerIsDue = Promise.withResolvers();
  let answered = false;

  await answerRoute(page, "GET", "setup", () => SETUP_READY);
  await answerRoute(page, "GET", `entity/studio/${String(first.id)}/monitoring`, () =>
    answered ? monitored : monitoringView(),
  );
  await answerRoute(page, "GET", `entity/studio/${String(second.id)}/monitoring`, () =>
    monitoringView(),
  );
  await answerRoute(page, "POST", `entity/studio/${String(first.id)}/monitor`, async () => {
    await answerIsDue.promise;
    answered = true;
    return monitored;
  });

  const notMonitored = page.getByRole("button", {
    name: WHISPARR_IN_WHISPARR_NOT_MONITORED,
    exact: true,
  });
  const waiting = page.getByText(WAITING_FOR_WHISPARR, { exact: true });
  await visit(page, `${baseUrl}/studio/${String(first.id)}`, notMonitored, "the first studio");
  const unmonitoredColours = await drawnColours(notMonitored);
  await notMonitored.click();
  await page.getByRole("menuitem", { name: SCOPE_FUTURE_SCENES, exact: true }).click();
  await confirmAction(page, SCOPE_FUTURE_SCENES);
  await expect(waiting.first()).toBeVisible();

  await page.getByRole("link", { name: `Part of ${second.name}`, exact: true }).click();
  await expect(page.getByRole("heading", { name: second.name })).toBeVisible();
  await expect(notMonitored).toBeEnabled();
  await expect(waiting).toHaveCount(0);

  const answer = page.waitForResponse((response) => response.url().endsWith("/monitor"));
  answerIsDue.resolve();
  await answer;

  await page.goBack();
  // A pointer over the control changes its border colour.
  await page.mouse.move(0, 0);
  await expect(page.getByRole("heading", { name: first.name })).toBeVisible();
  const monitoredControl = page.getByRole("button", {
    name: whisparrMonitoredName("futureScenes"),
    exact: true,
  });
  await expect(monitoredControl).toBeVisible();
  const monitoredColours = await drawnColours(monitoredControl);
  expect(monitoredColours.border, "Monitored has the border colour of Unmonitored").not.toBe(
    unmonitoredColours.border,
  );
  expect(monitoredColours.fill, "Monitored fills the control").toBe(unmonitoredColours.fill);
});
