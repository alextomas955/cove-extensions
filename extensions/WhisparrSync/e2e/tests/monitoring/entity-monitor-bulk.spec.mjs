// Cove matches an action's declared entity types by exact string against its own plural, and draws
// no button and no error where they differ.
import { expect } from "@cove-extensions/e2e";
import { visit } from "@cove-extensions/e2e/visit";

import {
  SCOPE_FUTURE_SCENES,
  VERB_LABEL,
} from "../../../src/WhisparrSync.Ui/src/common/ui/copy.ts";
import { ownFile, test } from "../../lib/connected-fixture.mjs";
import { extensionRoute, STASHDB_ENDPOINT, WHISPARR_ROOT } from "../../lib/contract.mjs";
import { expectRecorded, followJob } from "../../lib/job-steps.mjs";
import {
  cardToggles,
  chooserPanel,
  confirmAction,
  selectFirstCards,
  selectionResult,
} from "../../lib/page-steps.mjs";
import {
  commandNamesWhenIdle,
  sceneResource,
  searching,
  whisparrAcquisitionSurface,
  whisparrEntity,
} from "../../lib/whisparr-instance.mjs";
import {
  seedCovePerformer,
  seedCoveStudio,
  seedCoveVideo,
} from "../../lib/whisparr-sync-fixtures.mjs";

// Typed by hand, because the wording is asserted.
const SYNCED_ONE_OF_TWO =
  "Sync my scenes of 2 studios: 1 scene added, 1 file linked, 1 studio skipped (not in Whisparr).";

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
  await expect(bulkButton(page)).toBeVisible();

  await visit(page, `${baseUrl}/studios`, cardToggles(page).first(), "the studios page");
  await selectFirstCards(page, studioForeignIds.length, "the studios page", { onlyCards: true });
  await bulkButton(page).click();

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
  );
  await confirmAction(page, SCOPE_FUTURE_SCENES);
  const { jobId } = await (await enqueued).json();

  // The two studios, and the linking of their files.
  expect(await followJob(api, jobId, "the bulk monitor job")).toMatchObject({
    unitsSucceeded: 3,
    unitsFailed: 0,
    unitsSkipped: 0,
  });
  await expect(
    selectionResult(page, `${SCOPE_FUTURE_SCENES} of 2 studios: 2 studios monitored.`),
    "the page does not say how the run ended",
  ).toBeVisible();
  expect(await monitoredOnInstance()).toEqual([true, true]);
  expect(searching(await commandNamesWhenIdle(instance))).toEqual([]);
});

test.describe("with a metadata source that Whisparr can add scenes from", () => {
  test.use({ stashdbStub: true });

  test("one row syncs the selected studios, skips the one that Whisparr does not have, and downloads nothing", async ({
    page,
    baseUrl,
    connected,
    isolatedCove,
  }) => {
    const { api, instance, run, studio, whisparr } = connected;
    const sceneId = `cove-e2e-scene-${run}`;
    const sceneFile = { destDir: `${WHISPARR_ROOT}/mine`, destName: "a name I chose 480p.mp4" };
    await ownFile({
      api,
      isolatedCove,
      instanceContainer: whisparr.container,
      instanceMount: WHISPARR_ROOT,
      studio,
      ...sceneFile,
      identity: { endpoint: STASHDB_ENDPOINT, remoteId: sceneId },
    });
    const lacking = await seedCoveStudio(api, {
      name: `Lacking Studio ${run}`,
      remoteIds: [{ endpoint: STASHDB_ENDPOINT, remoteId: `cove-e2e-lacking-studio-${run}` }],
    });
    const sceneOfLacking = `cove-e2e-lacking-scene-${run}`;
    await seedCoveVideo(api, {
      title: `Lacking ${run}`,
      studioId: lacking.id,
      remoteIds: [{ endpoint: STASHDB_ENDPOINT, remoteId: sceneOfLacking }],
    });

    await visit(page, `${baseUrl}/studios`, cardToggles(page).first(), "the studios page");
    await selectFirstCards(page, 2, "the studios page", { onlyCards: true });
    await bulkButton(page).click();
    const enqueued = page.waitForResponse(
      (response) => new URL(response.url()).pathname === extensionRoute("entities/bulk-monitor"),
    );
    await chooserPanel(page, 2)
      .getByRole("menuitem", { name: VERB_LABEL.sync, exact: true })
      .click();
    const { jobId } = await (await enqueued).json();
    await followJob(api, jobId, "the sync of the selected studios");
    await expect(
      selectionResult(page, SYNCED_ONE_OF_TWO),
      "the page does not say how the run ended",
    ).toBeVisible();

    const synced = await sceneResource(instance, sceneId);
    expect(synced?.monitored).toBe(false);
    await expectRecorded(instance, synced.id, [`${sceneFile.destDir}/${sceneFile.destName}`]);
    expect(await sceneResource(instance, sceneOfLacking)).toBeUndefined();
    expect(searching(await commandNamesWhenIdle(instance))).toEqual([]);
  });
});
