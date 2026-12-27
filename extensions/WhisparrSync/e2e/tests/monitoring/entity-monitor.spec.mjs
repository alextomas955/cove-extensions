// The entity control on Cove's studio and performer pages, against a real Whisparr: where the host
// draws it, what a press leaves on the instance, and that only the search row starts a search.
import { randomUUID } from "node:crypto";

import { expect } from "@cove-extensions/e2e";
import { visit } from "@cove-extensions/e2e/visit";

import {
  SCOPE_FUTURE_SCENES,
  VERB_LABEL,
} from "../../../src/WhisparrSync.Ui/src/common/ui/copy.ts";
import {
  ACTION_ADD_MY_SCENES,
  ACTION_SEARCH_ALL_MONITORED,
  WHISPARR_IN_WHISPARR_NOT_MONITORED,
  WHISPARR_MONITORED,
  WHISPARR_NO_USABLE_ID,
} from "../../../src/WhisparrSync.Ui/src/monitoring/monitoringCopy.ts";
import { SPEC_BUDGET_MS, test } from "../../lib/connected-fixture.mjs";
import { extensionRoute, STASHDB_ENDPOINT } from "../../lib/contract.mjs";
import { followJob } from "../../lib/job-steps.mjs";
import { confirmAction, hostEditButton, monitoredMenu } from "../../lib/page-steps.mjs";
import { commandNamesWhenIdle } from "../../lib/whisparr-commands.mjs";
import {
  sceneResource,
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
const SCENE_ADDED = "1 scene added.";

const CONTROL_BUDGET_MS = 60_000;
const GESTURE_BUDGET_MS = 60_000;

test.describe.configure({ timeout: SPEC_BUDGET_MS });
test.use({ stashdbStub: true });

/** The extension's control while it reports `status`, which leads its accessible name. */
const controlReading = (page, status) =>
  page.getByRole("button", { name: new RegExp(`^${status}`) });

/** Opens an entity's page and insists the host drew the control to the left of its own Edit. */
async function expectControlLeftOfEdit(page, baseUrl, path) {
  await visit(page, `${baseUrl}${path}`, hostEditButton(page), path);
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
  const sceneId = `cove-e2e-scene-${run}`;
  await seedCoveVideo(api, {
    title: `Scene ${run}`,
    studioId: studio.id,
    remoteIds: [{ endpoint: STASHDB_ENDPOINT, remoteId: sceneId }],
  });
  const unlinkedStudio = await seedCoveStudio(api, { name: `Unlinked ${run}` });

  await expectControlLeftOfEdit(page, baseUrl, `/performer/${String(performer.id)}`);

  // A studio with no StashDB ID. Its press states the reason and offers nothing to choose.
  await visit(
    page,
    `${baseUrl}/studio/${String(unlinkedStudio.id)}`,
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
  const monitoring = page.waitForResponse((response) =>
    new URL(response.url()).pathname.endsWith("/monitor"),
  );
  await confirmAction(page, SCOPE_FUTURE_SCENES);
  const monitorJob = (await (await monitoring).json()).jobId;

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
  // The page reads the studio again when the job ends, and its rows take no press meanwhile.
  await followJob(api, monitorJob, "the job behind the monitor press");
  await visit(page, `${baseUrl}/studio/${String(studio.id)}`, monitored, "the monitored studio");
  await monitored.click();

  const enqueued = page.waitForResponse((response) =>
    new URL(response.url()).pathname.endsWith("/add-my-scenes"),
  );
  await monitoredMenu(page)
    .getByRole("menuitem", { name: ACTION_ADD_MY_SCENES, exact: true })
    .click();
  const { jobId } = await (await enqueued).json();
  await followJob(api, jobId, "the add-my-scenes run");
  await expect(page.getByRole("status").filter({ hasText: SCENE_ADDED })).toBeVisible({
    timeout: GESTURE_BUDGET_MS,
  });
  expect((await sceneResource(instance, sceneId))?.monitored).toBe(false);

  expect(
    searching(await commandNamesWhenIdle(instance)),
    "a search was started before one was asked for",
  ).toEqual([]);
  expect((await whisparrActivity(instance)).queueTotal).toBe(before.queueTotal);

  // The menu closes over an action that starts a job, whose result stands under the control.
  await expect(monitoredMenu(page)).toBeHidden();
  await monitored.click();
  await monitoredMenu(page)
    .getByRole("menuitem", { name: ACTION_SEARCH_ALL_MONITORED, exact: true })
    .click();
  const searched = page.waitForResponse((response) =>
    new URL(response.url()).pathname.endsWith("/search-all-monitored"),
  );
  await confirmAction(page, ACTION_SEARCH_ALL_MONITORED);
  await searched;
  // Read off the instance, because the route answers whether or not a command was started.
  expect(
    searching(await commandNamesWhenIdle(instance)),
    "one press did not start exactly one search",
  ).toHaveLength(1);

  await expect(monitoredMenu(page)).toBeHidden();
  await monitored.click();
  await monitoredMenu(page)
    .getByRole("menuitem", { name: VERB_LABEL.unmonitor, exact: true })
    .click();
  await expect.poll(studioMonitored, { timeout: GESTURE_BUDGET_MS }).toBe(false);
  await expect(held).toBeVisible({ timeout: GESTURE_BUDGET_MS });
});
