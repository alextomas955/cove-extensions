// @ts-check
// Cove's own dialog, whose text changes when the number of scenes arrives. The requests are answered
// here, so no Whisparr is started and no metadata source is asked.
import { randomUUID } from "node:crypto";

import { expect } from "@cove-extensions/e2e";
import { visit } from "@cove-extensions/e2e/visit";

import {
  monitoringView,
  SCENE_COUNT,
  SETUP_READY,
} from "../../../src/WhisparrSync.Ui/src/common/lib/testAnswers.ts";
import {
  CANCEL,
  countingScenes,
  SCOPE_ALL_SCENES,
  scenesListed,
} from "../../../src/WhisparrSync.Ui/src/common/ui/copy.ts";
import { WHISPARR_IN_WHISPARR_NOT_MONITORED } from "../../../src/WhisparrSync.Ui/src/monitoring/monitoringCopy.ts";
import { answerRoute } from "../../lib/scripted-routes.mjs";
import { seedCoveStudio, test } from "../../lib/whisparr-sync-fixtures.mjs";

/** @import { SceneCountView } from "../../../src/WhisparrSync.Ui/src/wire/index.ts" */

test("the question opens at once on a small phone, and the number comes into it while it is open", async ({
  page,
  baseUrl,
  api,
}) => {
  await page.setViewportSize({ width: 360, height: 740 });
  const studio = await seedCoveStudio(api, { name: `Example ${randomUUID().slice(0, 8)}` });
  /** @type {PromiseWithResolvers<SceneCountView>} */
  const count = Promise.withResolvers();
  await answerRoute(page, "GET", "setup", () => SETUP_READY);
  await answerRoute(page, "GET", `entity/studio/${String(studio.id)}/monitoring`, () =>
    monitoringView({ kind: "studio" }),
  );
  await answerRoute(page, "POST", "entity/studio/scene-count", () => count.promise);
  const control = page.getByRole("button", {
    name: WHISPARR_IN_WHISPARR_NOT_MONITORED,
    exact: true,
  });
  await visit(page, `${baseUrl}/studio/${String(studio.id)}`, control, "the studio");

  await control.click();
  await page.getByRole("menuitem", { name: SCOPE_ALL_SCENES, exact: true }).click();
  const dialog = page.getByRole("dialog", { name: SCOPE_ALL_SCENES, exact: true });
  await expect(dialog).toContainText(countingScenes("stashDb"));
  const cancel = dialog.getByRole("button", { name: CANCEL, exact: true });
  await expect(cancel).toBeFocused();

  count.resolve(SCENE_COUNT);
  await expect(dialog).toContainText(
    scenesListed({ source: "stashDb", scenes: 1665, asked: 1, leftOut: 0, kind: "studio" }),
  );
  await expect(dialog).toBeInViewport({ ratio: 1 });
  await expect(cancel).toBeFocused();

  await page.keyboard.press("Escape");
  await expect(dialog).toHaveCount(0);
  await expect(control).toBeFocused();
});
