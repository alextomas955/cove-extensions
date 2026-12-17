// The entity control on Cove's studio and performer pages, against a real Whisparr: where the host
// draws it, what a press leaves on the instance, and that neither monitoring an entity nor adding its
// scenes starts a search.
import { randomUUID } from "node:crypto";

import {
  ACTION_ADD_ALL_MISSING,
  MENU_UNMONITOR,
  SCOPE_FUTURE_SCENES,
  WHISPARR_IN_WHISPARR_NOT_MONITORED,
  WHISPARR_MONITORED,
  WHISPARR_STATUS_UNKNOWN,
} from "../../../src/WhisparrSync.Ui/src/common/ui/copy.ts";
import { extensionRoute, SETTLE_DWELL_MS, STASHDB_ENDPOINT } from "../../lib/contract.mjs";
import { followJob, hostEditButton, monitoredMenu, visit } from "../../lib/steps.mjs";
import {
  expect,
  searching,
  seedCovePerformer,
  seedCoveStudio,
  seedCoveVideo,
  SPEC_BUDGET_MS,
  test,
  whisparrAcquisitionSurface,
  whisparrActivity,
} from "../../lib/connected-fixture.mjs";

// Typed by hand, because its wording is asserted.
const NO_STASHDB_LINK_FOR_THIS_STUDIO =
  "Cove has no StashDB link for this studio, and your Whisparr finds studios only by StashDB. Link it to StashDB in Cove first.";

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

test("the control is drawn on both detail pages, and monitors a studio, adds its scenes and unmonitors it without starting a search", async ({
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

  // A studio with no StashDB link. The reason is the control's name and its hover text.
  await visit(
    page,
    baseUrl,
    `/studio/${String(unlinkedStudio.id)}`,
    hostEditButton(page),
    "the unlinked studio's detail page",
  );
  const refused = controlReading(page, WHISPARR_STATUS_UNKNOWN);
  const spoken = `Whisparr, status unknown, ${NO_STASHDB_LINK_FOR_THIS_STUDIO}`;
  await expect(refused).toHaveAccessibleName(spoken, { timeout: CONTROL_BUDGET_MS });
  await expect(refused).toHaveAttribute("title", spoken);
  await expect(refused).toBeDisabled();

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
  await menu.getByRole("menuitemradio", { name: SCOPE_FUTURE_SCENES, exact: true }).click();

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
  await expect(controlReading(page, WHISPARR_MONITORED)).toBeVisible({
    timeout: GESTURE_BUDGET_MS,
  });

  // The menu stays open across an action. The instance refuses an identifier its metadata source
  // does not know, so the one scene is offered and refused.
  const enqueued = page.waitForResponse((response) =>
    new URL(response.url()).pathname.endsWith("/add-all-missing"),
  );
  await monitoredMenu(page)
    .getByRole("menuitem", { name: ACTION_ADD_ALL_MISSING, exact: true })
    .click();
  const { jobId } = await (await enqueued).json();
  expect(await followJob(api, jobId, "the add-all-missing run")).toMatchObject({
    summary: "0 registered, 0 already held, 1 refused. 0 recorded by Whisparr, 0 refused.",
  });

  // Watched for a while, because a command the instance has not issued yet reads the same as one it
  // never will. The roster is not expected to be empty: the instance runs scheduled tasks.
  await page.waitForTimeout(SETTLE_DWELL_MS);
  const after = await whisparrActivity(instance);
  expect(searching(after.commandNames)).toEqual([]);
  expect(after.queueTotal).toBe(before.queueTotal);

  await monitoredMenu(page).getByRole("menuitem", { name: MENU_UNMONITOR, exact: true }).click();
  await expect.poll(studioMonitored, { timeout: GESTURE_BUDGET_MS }).toBe(false);
  await expect(held).toBeVisible({ timeout: GESTURE_BUDGET_MS });
});
