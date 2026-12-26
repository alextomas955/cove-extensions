// Steps on Cove's own pages that more than one spec takes.
import { expect } from "@cove-extensions/e2e";
import { pollUntil } from "@cove-extensions/e2e/poll";

import { SCOPE_FUTURE_SCENES } from "../../src/WhisparrSync.Ui/src/common/ui/copy.ts";
import {
  WHISPARR_IN_WHISPARR_NOT_MONITORED,
  WHISPARR_MONITORED,
} from "../../src/WhisparrSync.Ui/src/monitoring/monitoringCopy.ts";
import { confirmAction, monitoredMenu, visit } from "./steps.mjs";

const CONTROL_BUDGET_MS = 60_000;
const GESTURE_BUDGET_MS = 60_000;

/**
 * The scene tab on Cove's video page, by the label the manifest advertises it under.
 *
 * @param {import("@cove-extensions/e2e").Page} page
 */
export const whisparrTab = (page) =>
  page.getByRole("tab", { name: "Whisparr", exact: true }).first();

/** Monitors the seeded studio from its own page, and waits for the instance's row to say so. */
export async function monitorStudio(page, baseUrl, studio, studioMonitored) {
  const control = page
    .getByRole("button", { name: new RegExp(`^${WHISPARR_IN_WHISPARR_NOT_MONITORED}`) })
    .first();
  await visit(page, baseUrl, `/studio/${String(studio.id)}`, control, "the studio detail page");
  await expect(
    control,
    `the control does not report the seeded studio as unmonitored within ${String(CONTROL_BUDGET_MS)}ms, so the read did not reach the instance`,
  ).toBeVisible({ timeout: CONTROL_BUDGET_MS });
  await control.click();

  const menu = page.getByRole("menu", { name: WHISPARR_IN_WHISPARR_NOT_MONITORED });
  await expect(menu, "the control opened no menu").toBeVisible({ timeout: CONTROL_BUDGET_MS });
  await menu.getByRole("menuitem", { name: SCOPE_FUTURE_SCENES, exact: true }).click();
  await confirmAction(page, SCOPE_FUTURE_SCENES);
  await pollUntil(studioMonitored, (monitored) => monitored === true, {
    timeoutMs: GESTURE_BUDGET_MS,
    label: "the instance's own row after the monitor gesture",
  });
  // The confirmation closed the menu, so it is opened again on the control as it now reads.
  const monitored = page
    .getByRole("button", { name: new RegExp(`^${WHISPARR_MONITORED}`) })
    .first();
  await expect(
    monitored,
    "the control does not report the studio as monitored, so the rows a monitored entity offers are out of reach",
  ).toBeVisible({ timeout: GESTURE_BUDGET_MS });
  await monitored.click();
  await expect(monitoredMenu(page), "the monitored control opened no menu").toBeVisible();
}
