// Cove matches an action's declared entity types by exact string against its own plural, and draws
// no button and no error where they differ.
import { expect } from "@cove-extensions/e2e";
import { visit } from "@cove-extensions/e2e/visit";

import { SCOPE_FUTURE_SCENES } from "../../../src/WhisparrSync.Ui/src/common/ui/copy.ts";
import { SPEC_BUDGET_MS, test } from "../../lib/connected-fixture.mjs";
import { extensionRoute, STASHDB_ENDPOINT } from "../../lib/contract.mjs";
import { followJob } from "../../lib/job-steps.mjs";
import {
  cardToggles,
  chooserPanel,
  confirmAction,
  selectFirstCards,
  selectionResult,
} from "../../lib/page-steps.mjs";
import {
  searching,
  whisparrAcquisitionSurface,
  whisparrActivity,
  whisparrEntity,
} from "../../lib/whisparr-instance.mjs";
import { seedCovePerformer, seedCoveStudio } from "../../lib/whisparr-sync-fixtures.mjs";

const BULK_BUTTON_BUDGET_MS = 60_000;
const ENQUEUE_BUDGET_MS = 60_000;

test.describe.configure({ timeout: SPEC_BUDGET_MS });

const bulkButton = (page) => page.getByRole("button", { name: "Whisparr", exact: true });

test("the bulk button is on both selection bars, and one gesture monitors every selected studio without starting a search", async ({
  page,
  baseUrl,
  connected,
}) => {
  const { api, instance, remoteId, run, whisparr } = connected;

  expect(await whisparrAcquisitionSurface(instance)).toEqual({ indexers: 0, downloadClients: 0 });

  const studioForeignIds = [remoteId, `cove-e2e-bulk-studio-${run}`];
  await whisparr.seedEntity({
    kind: "studio",
    foreignId: studioForeignIds[1],
    title: `Cove E2E Bulk Studio ${run}`,
  });
  await seedCoveStudio(api, {
    name: `Bulk Studio ${run}`,
    remoteIds: [{ endpoint: STASHDB_ENDPOINT, remoteId: studioForeignIds[1] }],
  });
  await seedCovePerformer(api, { name: `Bulk Performer ${run}` });

  const monitoredOnInstance = () =>
    Promise.all(
      studioForeignIds.map(
        async (foreignId) => (await whisparrEntity(instance, "studio", foreignId))?.monitored,
      ),
    );
  expect(await monitoredOnInstance()).toEqual([false, false]);

  await visit(page, `${baseUrl}/performers`, cardToggles(page).first(), "the performers page");
  await selectFirstCards(page, 1, "the performers page", { onlyCards: true });
  await expect(bulkButton(page)).toBeVisible({ timeout: BULK_BUTTON_BUDGET_MS });

  await visit(page, `${baseUrl}/studios`, cardToggles(page).first(), "the studios page");
  await selectFirstCards(page, studioForeignIds.length, "the studios page", { onlyCards: true });
  await bulkButton(page).click({ timeout: BULK_BUTTON_BUDGET_MS });

  // Cove calls the handler with no event, so the panel finds the pressed button by its focus.
  const chooser = chooserPanel(page, studioForeignIds.length);
  await expect(chooser).toBeVisible();
  const pressed = await bulkButton(page).boundingBox();
  const menu = await chooser.boundingBox();
  expect(
    {
      isBelow: menu.y >= pressed.y + pressed.height,
      overlaps: menu.x < pressed.x + pressed.width && menu.x + menu.width > pressed.x,
    },
    "the panel did not open under the selection-bar button that was pressed",
  ).toEqual({ isBelow: true, overlaps: true });

  await chooser.getByRole("menuitem", { name: SCOPE_FUTURE_SCENES, exact: true }).click();
  const enqueued = page.waitForResponse(
    (response) => new URL(response.url()).pathname === extensionRoute("entities/bulk-monitor"),
    { timeout: ENQUEUE_BUDGET_MS },
  );
  await confirmAction(page, SCOPE_FUTURE_SCENES);
  const { jobId } = await (await enqueued).json();

  // The two studios, and the linking of their files.
  expect(await followJob(api, jobId, "the bulk monitor job")).toMatchObject({
    entitiesApplied: 3,
    entitiesRefused: 0,
    entitiesPassedOver: 0,
  });
  await expect(
    selectionResult(page, `${SCOPE_FUTURE_SCENES} of 2 studios: 2 studios monitored.`),
    "the page does not say how the run ended",
  ).toBeVisible({ timeout: ENQUEUE_BUDGET_MS });
  expect(await monitoredOnInstance()).toEqual([true, true]);
  expect(searching((await whisparrActivity(instance)).commandNames)).toEqual([]);
});
