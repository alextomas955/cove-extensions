// @ts-check
// The Whisparr control across a change of page inside Cove. The control's own requests are answered
// here, so no Whisparr is started.
import { randomUUID } from "node:crypto";

import {
  monitoringView,
  SETUP_READY,
} from "../../../src/WhisparrSync.Ui/src/common/lib/testAnswers.ts";
import {
  SCOPE_FUTURE_SCENES,
  WAITING_FOR_WHISPARR,
} from "../../../src/WhisparrSync.Ui/src/common/ui/copy.ts";
import {
  WHISPARR_IN_WHISPARR_NOT_MONITORED,
  WHISPARR_MONITORED,
} from "../../../src/WhisparrSync.Ui/src/monitoring/monitoringCopy.ts";
import { answerRoute } from "../../lib/scripted-routes.mjs";
import { confirmAction, visit } from "../../lib/steps.mjs";
import { expect, seedCoveStudio, test } from "../../lib/whisparr-sync-fixtures.mjs";

test("another studio's control shows nothing of a press that still waits for its answer", async ({
  page,
  baseUrl,
  api,
}) => {
  const parent = await seedCoveStudio(api, { name: `Parent ${randomUUID().slice(0, 8)}` });
  const studio = await seedCoveStudio(api, {
    name: `Studio ${randomUUID().slice(0, 8)}`,
    parentId: parent.id,
  });
  /** @type {PromiseWithResolvers<ReturnType<typeof monitoringView>>} */
  const answer = Promise.withResolvers();
  await answerRoute(page, "GET", "setup", () => SETUP_READY);
  await answerRoute(page, "GET", `entity/studio/${String(studio.id)}/monitoring`, () =>
    monitoringView(),
  );
  await answerRoute(page, "GET", `entity/studio/${String(parent.id)}/monitoring`, () =>
    monitoringView({ monitored: true, scope: "allScenes" }),
  );
  await answerRoute(
    page,
    "POST",
    `entity/studio/${String(studio.id)}/monitor`,
    () => answer.promise,
  );
  /** @param {string} status */
  const controlReading = (status) =>
    page.getByRole("button", { name: new RegExp(`^${status}`) }).first();
  const waiting = page.getByText(WAITING_FOR_WHISPARR, { exact: true }).first();

  await visit(
    page,
    baseUrl,
    `/studio/${String(studio.id)}`,
    controlReading(WHISPARR_IN_WHISPARR_NOT_MONITORED),
    "the studio detail page",
  );
  await controlReading(WHISPARR_IN_WHISPARR_NOT_MONITORED).click();
  await page.getByRole("menuitem", { name: SCOPE_FUTURE_SCENES, exact: true }).click();
  await confirmAction(page, SCOPE_FUTURE_SCENES);
  await expect(waiting).toBeVisible();

  await page.getByRole("link", { name: `Part of ${parent.name}`, exact: true }).click();
  await expect(controlReading(WHISPARR_MONITORED)).toBeEnabled();
  await expect(waiting).toHaveCount(0);

  const answered = page.waitForResponse((response) => response.url().endsWith("/monitor"));
  answer.resolve(monitoringView({ refusal: "instanceRefused" }));
  await answered;
  await expect(controlReading(WHISPARR_MONITORED)).toBeEnabled();
  await expect(page.getByText(/^Whisparr refused the change/)).toHaveCount(0);
});
