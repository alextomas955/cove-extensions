// The steps a spec takes to get a reflect-owned run started, and to read what it left behind.
//
// None of these asserts anything about the folder this product hands an instance. They set the
// instance's hard-link setting, monitor the seeded studio, press the row and read the instance's
// file rows afterwards: the arrangement a spec needs around its own assertions. A copy in every
// spec that drives a run drifts, and a drifted copy is a spec doing something slightly different
// from the one beside it for no reason anybody chose.
import { expect } from "@cove-extensions/e2e";
import { attemptUntil, pollUntil } from "@cove-extensions/e2e/poll";

import { SCOPE_FUTURE_SCENES } from "../../src/WhisparrSync.Ui/src/common/ui/copy.ts";
import {
  ACTION_REFLECT_OWNED,
  WHISPARR_IN_WHISPARR_NOT_MONITORED,
  WHISPARR_MONITORED,
} from "../../src/WhisparrSync.Ui/src/monitoring/monitoringCopy.ts";
import { confirmAction, monitoredMenu, visit } from "./steps.mjs";
import { changeMediaManagement, instanceRead, ownedFileRows } from "./whisparr-sync-fixtures.mjs";

const HARD_LINK_SETTING = "copyUsingHardlinks";
const NAMING_PATH = "/api/v5/config/naming";
const RENAME_FOLDERS_SETTING = "autoRenameFolders";

const CONTROL_BUDGET_MS = 60_000;
const GESTURE_BUDGET_MS = 60_000;
const JOB_BUDGET_MS = 120_000;

/**
 * Turns the instance's hard-link setting on or off. The connected fixture turns it on, so a spec
 * turning it off is one about the setup check that reads it.
 */
export async function setHardLinks(instance, on) {
  const reported = await changeMediaManagement(instance, {
    [HARD_LINK_SETTING]: on,
    enableMediaInfo: false,
  });
  if (reported[HARD_LINK_SETTING] !== on) {
    throw new Error(
      `setHardLinks: the instance reports ${HARD_LINK_SETTING}=${JSON.stringify(reported[HARD_LINK_SETTING])} after being asked for ${String(on)}, so the run below is not the one the spec names`,
    );
  }
}

/** Every naming setting the instance holds, as it reports them. */
export const namingSettings = (instance) =>
  instanceRead(
    instance,
    NAMING_PATH,
    "naming settings",
    (json) => typeof json?.standardSceneFormat === "string",
  );

/**
 * Changes the named naming settings and answers with everything the instance then reports.
 *
 * The whole resource is read and written back, because these config routes REPLACE what they are
 * sent.
 */
export async function changeNaming(instance, change) {
  const wanted = { ...(await namingSettings(instance)), ...change };
  const written = await instance.put(NAMING_PATH, wanted);

  const reported = await namingSettings(instance);
  const refused = Object.keys(change).filter((member) => reported[member] !== change[member]);
  if (refused.length > 0) {
    throw new Error(
      `changeNaming: PUT ${NAMING_PATH} answered ${String(written.status)} and left ${refused.join(", ")} as it was: ${String(written.text).slice(0, 300)}`,
    );
  }
  return reported;
}

/** Turns the instance's automatic folder rename on or off. */
export async function setRenameFolders(instance, on) {
  const reported = await changeMediaManagement(instance, { [RENAME_FOLDERS_SETTING]: on });
  if (reported[RENAME_FOLDERS_SETTING] !== on) {
    throw new Error(
      `setRenameFolders: the instance reports ${RENAME_FOLDERS_SETTING}=${JSON.stringify(reported[RENAME_FOLDERS_SETTING])} after being asked for ${String(on)}, so the check below is not about what this spec set`,
    );
  }
}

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

/** Presses the reflect-owned row and answers what the browser itself received. */
export async function pressReflectOwned(page) {
  const answered = page.waitForResponse(
    (response) => new URL(response.url()).pathname.endsWith("/reflect-owned"),
    { timeout: GESTURE_BUDGET_MS },
  );
  const row = monitoredMenu(page).getByRole("menuitem", {
    name: ACTION_REFLECT_OWNED,
    exact: true,
  });
  await expect(row, `the menu offers no "${ACTION_REFLECT_OWNED}" row`).toBeVisible();
  await row.click();

  const response = await answered;
  const body = await response.json().catch(() => null);
  expect(
    body?.jobId,
    `the route answered ${JSON.stringify(body)} with no job id, so nothing could follow the run it started`,
  ).toBeTruthy();
  return body;
}

/**
 * The instance's own file rows for the seeded entry, polled until it holds one: its queue runs
 * behind a finished run. Answers with whether a row arrived, the rows, and the last read.
 */
export async function fileRowsAfter(instance, entryId) {
  return await attemptUntil(
    async (_signal, record) => {
      const rows = await ownedFileRows(instance, entryId);
      record(`${String(rows.length)} file row(s)`);
      return rows.length > 0 ? { value: rows } : null;
    },
    {
      timeoutMs: JOB_BUDGET_MS,
      intervalMs: 1_000,
      label: "the instance's own file rows for the seeded entry",
    },
  );
}
