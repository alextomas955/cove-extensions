// The entity control on Cove's studio and performer pages, against a real Whisparr: where the host
// draws it, what a press leaves on the instance, and that only the search row starts a search.
import { randomUUID } from "node:crypto";

import { expect } from "@cove-extensions/e2e";

import {
  SCOPE_FUTURE_SCENES,
  VERB_LABEL,
} from "../../../src/WhisparrSync.Ui/src/common/ui/copy.ts";
import {
  ACTION_ADD_ALL_MISSING,
  ACTION_SEARCH_ALL_MONITORED,
  WHISPARR_IN_WHISPARR_NOT_MONITORED,
  WHISPARR_MONITORED,
  WHISPARR_NO_USABLE_ID,
} from "../../../src/WhisparrSync.Ui/src/monitoring/monitoringCopy.ts";
import { SPEC_BUDGET_MS, test } from "../../lib/connected-fixture.mjs";
import { extensionRoute, SETTLE_DWELL_MS, STASHDB_ENDPOINT } from "../../lib/contract.mjs";
import { followJob } from "../../lib/job-steps.mjs";
import { confirmAction, hostEditButton, monitoredMenu, visit } from "../../lib/page-steps.mjs";
import {
  searching,
  whisparrAcquisitionSurface,
  whisparrActivity,
} from "../../lib/whisparr-instance.mjs";
import {
  seedCovePerformer,
  seedCoveStudio,
  seedCoveVideo,
} from "../../lib/whisparr-sync-fixtures.mjs";

// Typed by hand, because its wording is asserted.
const NO_STASHDB_LINK_FOR_THIS_STUDIO = "This studio has no StashDB ID";
const HOW_TO_LINK_THIS_STUDIO =
  'Whisparr finds studios only by StashDB ID. Add it under "Remote IDs" in the studio\'s Edit dialog.';
const ADD_REFUSED =
  "Nothing was added. Whisparr refused the scene. The reason is in Whisparr's System → Log Files. 0 imported by Whisparr.";

const CONTROL_BUDGET_MS = 60_000;
const GESTURE_BUDGET_MS = 60_000;

test.describe.configure({ timeout: SPEC_BUDGET_MS });

/** The extension's control while it reports `status`, which leads its accessible name. */
const controlReading = (page, status) =>
  page.getByRole("button", { name: new RegExp(`^${status}`) });

/** Opens an entity's page and insists the host drew the control to the left of its own Edit. */
async function expectControlLeftOfEdit(page, baseUrl, path) {
  await visit(page, baseUrl, path, hostEditButton(page), path);
  const control = controlReading(page, WHISPARR_IN_WHISPARR_NOT_MONITORED);
  await expect(control).toBeEnabled({ timeout: CONTROL_BUDGET_MS });

  const controlBox = await control.boundingBox();
  const editBox = await hostEditButton(page).boundingBox();
  expect(controlBox.x, `${path}: the control is not to the left of Edit`).toBeLessThan(editBox.x);
}

test("the control is drawn on both detail pages, and monitors a studio, adds its scenes and unmonitors it, and starts a search only from its search row", async ({
  page,
  baseUrl,
  connected,
}) => {
  const { api, instance, studio, studioMonitored, whisparr } = connected;

  expect(await whisparrAcquisitionSurface(instance)).toEqual({ indexers: 0, downloadClients: 0 });
  expect(await studioMonitored()).toBe(false);

  const run = randomUUID().slice(0, 8);
  const performerForeignId = `cove-e2e-performer-${run}`;
  await whisparr.seedEntity({
    kind: "performer",
    foreignId: performerForeignId,
    title: `Cove E2E Performer ${run}`,
  });
  const performer = await seedCovePerformer(api, {
    name: `Held Performer ${run}`,
    remoteIds: [{ endpoint: STASHDB_ENDPOINT, remoteId: performerForeignId }],
  });
  await seedCoveVideo(api, {
    title: `Scene ${run}`,
    studioId: studio.id,
    remoteIds: [{ endpoint: STASHDB_ENDPOINT, remoteId: `cove-e2e-scene-${run}` }],
  });
  const unlinkedStudio = await seedCoveStudio(api, { name: `Unlinked ${run}` });

  await expectControlLeftOfEdit(page, baseUrl, `/performer/${String(performer.id)}`);

  // A studio with no StashDB ID. Its press states the reason and offers nothing to choose.
  await visit(
    page,
    baseUrl,
    `/studio/${String(unlinkedStudio.id)}`,
    hostEditButton(page),
    "the unlinked studio's detail page",
  );
  const refused = controlReading(page, WHISPARR_NO_USABLE_ID);
  await expect(refused).toBeEnabled({ timeout: CONTROL_BUDGET_MS });
  await refused.click();
  await expect(
    page.getByRole("region", { name: NO_STASHDB_LINK_FOR_THIS_STUDIO, exact: true }),
  ).toContainText(HOW_TO_LINK_THIS_STUDIO);

  await expectControlLeftOfEdit(page, baseUrl, `/studio/${String(studio.id)}`);

  const held = controlReading(page, WHISPARR_IN_WHISPARR_NOT_MONITORED);
  const menu = page.getByRole("menu", { name: WHISPARR_IN_WHISPARR_NOT_MONITORED });
  const urlBeforeTheMenu = page.url();
  await held.click();
  await expect(menu).toBeVisible();
  await page.keyboard.press("Escape");
  await expect(menu).toBeHidden();
  expect(page.url(), "the host page reacted to the Escape that closed the menu").toBe(
    urlBeforeTheMenu,
  );

  const before = await whisparrActivity(instance);

  await held.click();
  await menu.getByRole("menuitem", { name: SCOPE_FUTURE_SCENES, exact: true }).click();
  await confirmAction(page, SCOPE_FUTURE_SCENES);

  await expect.poll(studioMonitored, { timeout: GESTURE_BUDGET_MS }).toBe(true);
  await expect
    .poll(
      async () => {
        const { json } = await api.get(
          extensionRoute(`entity/studio/${String(studio.id)}/monitoring`),
        );
        return { monitored: json?.monitored, refusal: json?.refusal };
      },
      { timeout: GESTURE_BUDGET_MS },
    )
    .toEqual({ monitored: true, refusal: "none" });
  // A confirmed row closes the menu before its dialog opens, so it is opened again.
  const monitored = controlReading(page, WHISPARR_MONITORED);
  await expect(monitored).toBeVisible({ timeout: GESTURE_BUDGET_MS });
  await expect(monitoredMenu(page)).toBeHidden();
  await monitored.click();

  // The instance refuses an identifier its metadata source does not know, so the one scene is
  // offered and refused. A job in which every scene failed is a failed job.
  const enqueued = page.waitForResponse((response) =>
    new URL(response.url()).pathname.endsWith("/add-all-missing"),
  );
  await monitoredMenu(page)
    .getByRole("menuitem", { name: ACTION_ADD_ALL_MISSING, exact: true })
    .click();
  const { jobId } = await (await enqueued).json();
  await followJob(api, jobId, "the add-all-missing run", { ends: "failed" });
  await expect(page.getByRole("status").filter({ hasText: ADD_REFUSED })).toBeVisible({
    timeout: GESTURE_BUDGET_MS,
  });

  // Watched for a while, because a command the instance has not issued yet reads the same as one it
  // never will. The roster is not expected to be empty: the instance runs scheduled tasks.
  await page.waitForTimeout(SETTLE_DWELL_MS);
  const after = await whisparrActivity(instance);
  expect(searching(after.commandNames), "a search was started before one was asked for").toEqual(
    [],
  );
  expect(after.queueTotal).toBe(before.queueTotal);

  // The menu closes over an action that starts a job, whose result stands under the control.
  await expect(monitoredMenu(page)).toBeHidden();
  await monitored.click();
  await monitoredMenu(page)
    .getByRole("menuitem", { name: ACTION_SEARCH_ALL_MONITORED, exact: true })
    .click();
  await confirmAction(page, ACTION_SEARCH_ALL_MONITORED);
  // Read off the instance, because the route answers whether or not a command was started.
  await expect
    .poll(async () => searching((await whisparrActivity(instance)).commandNames), {
      timeout: GESTURE_BUDGET_MS,
    })
    .not.toEqual([]);

  await expect(monitoredMenu(page)).toBeHidden();
  await monitored.click();
  await monitoredMenu(page)
    .getByRole("menuitem", { name: VERB_LABEL.unmonitor, exact: true })
    .click();
  await expect.poll(studioMonitored, { timeout: GESTURE_BUDGET_MS }).toBe(false);
  await expect(held).toBeVisible({ timeout: GESTURE_BUDGET_MS });
});
