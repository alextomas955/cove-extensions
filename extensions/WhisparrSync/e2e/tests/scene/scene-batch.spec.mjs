// Cove matches an action's declared entity types against the spelling its own selection bar passes,
// which is singular for videos, and resolves the handler by exact string. It does nothing, with no
// error, when either differs.
import { expect } from "@cove-extensions/e2e";
import { hostJobs } from "@cove-extensions/e2e/cove-api";
import { visit } from "@cove-extensions/e2e/visit";

import { ownFile, test } from "../../lib/connected-fixture.mjs";
import {
  EXTENSION_ID,
  extensionRoute,
  STASHDB_ENDPOINT,
  WHISPARR_ROOT,
} from "../../lib/contract.mjs";
import { expectRecorded, followJob } from "../../lib/job-steps.mjs";
import {
  cardToggles,
  chooserPanel,
  confirmAction,
  selectFirstCards,
  selectionResult,
} from "../../lib/page-steps.mjs";
import { commandNamesWhenIdle, sceneResource, searching } from "../../lib/whisparr-instance.mjs";
import { seedScene } from "../../lib/whisparr-sync-fixtures.mjs";

// Typed by hand, because the wording is asserted.
const BATCH_BUTTON_LABEL = "Whisparr";
const MONITOR = "Monitor";
const SYNC_MY_SCENES = "Sync my scenes";
const EVERY_SCENE_MONITORED = "Monitor 2 scenes: 2 scenes monitored.";
const ONE_ADDED_AND_BOTH_LINKED = "Sync 2 scenes: 1 scene added, 2 files linked.";
const ONE_NOT_IN_WHISPARR = "Monitor 2 scenes: 1 scene monitored, 1 skipped (not in Whisparr).";

const BATCH_ROUTE = extensionRoute("scenes/batch");
const SCENE_BATCH_JOB_TYPE = `ext:${EXTENSION_ID}:scene-batch`;

const SEEDED_SCENES = 2;

const batchButton = (page) => page.getByRole("button", { name: BATCH_BUTTON_LABEL, exact: true });

const selectedCards = (page) => page.getByRole("button", { name: "Deselect item", exact: true });

const chooserRow = (page, name) =>
  chooserPanel(page, SEEDED_SCENES).getByRole("menuitem", { name, exact: true });

test.describe("scene batch", () => {
  test("cancel keeps the selection, and one row starts one background run over it", async ({
    page,
    baseUrl,
    connected,
  }) => {
    const { api: coveApi, instance, whisparr } = connected;

    const batchRequests = [];
    page.on("request", (request) => {
      if (new URL(request.url()).pathname === BATCH_ROUTE) batchRequests.push(request.method());
    });

    const scenes = [];
    for (let seeded = 0; seeded < SEEDED_SCENES; seeded++) {
      scenes.push(await seedScene(coveApi, "Batch scene", { whisparr, monitored: false }));
    }

    await visit(page, `${baseUrl}/videos`, cardToggles(page).first(), "the videos page");
    await selectFirstCards(page, SEEDED_SCENES, "the videos page");
    await batchButton(page).click();
    await expect(chooserPanel(page, SEEDED_SCENES)).toBeVisible();
    await page.keyboard.press("Escape");
    await expect(chooserPanel(page, SEEDED_SCENES)).toBeHidden();
    expect(batchRequests, "cancelling reached the batch route").toEqual([]);
    await expect(selectedCards(page), "cancelling cleared the selection").toHaveCount(
      SEEDED_SCENES,
    );

    await batchButton(page).click();
    const enqueued = page.waitForResponse(
      (response) => new URL(response.url()).pathname === BATCH_ROUTE,
    );
    await chooserRow(page, MONITOR).click();
    await confirmAction(page, MONITOR);
    const answered = await enqueued;
    expect(answered.status(), "the batch route refused the run").toBeLessThan(400);
    const { jobId } = await answered.json();
    await followJob(coveApi, jobId, "the scene batch run");
    const result = selectionResult(page, EVERY_SCENE_MONITORED);
    await expect(result, "the page does not say how the run ended").toBeVisible();
    await expect(result).toBeInViewport();

    expect(batchRequests, "one press did not send exactly one request").toEqual(["POST"]);
    const runs = (await hostJobs(coveApi)).filter((job) => job.type === SCENE_BATCH_JOB_TYPE);
    expect(runs, "one press did not start exactly one run").toHaveLength(1);
    expect(runs[0]).toMatchObject({
      id: jobId,
      unitsTotal: SEEDED_SCENES,
      unitsSucceeded: SEEDED_SCENES,
      unitsFailed: 0,
      unitsSkipped: 0,
    });

    for (const { remoteId } of scenes) {
      const held = await sceneResource(instance, remoteId);
      expect(held?.monitored, `the instance does not monitor ${remoteId}`).toBe(true);
    }

    expect(
      searching(await commandNamesWhenIdle(instance)),
      "monitoring the selection started a search",
    ).toEqual([]);
  });

  test("the result says why a scene was skipped, and does not come back after a visit to another page", async ({
    page,
    baseUrl,
    connected,
  }) => {
    const { api: coveApi, run, whisparr } = connected;
    await seedScene(coveApi, `Mixed ${run} held`, { whisparr, monitored: false });
    await seedScene(coveApi, `Mixed ${run} not held`);

    await visit(
      page,
      `${baseUrl}/videos?q=Mixed%20${run}`,
      cardToggles(page).first(),
      "the videos page",
    );
    await selectFirstCards(page, SEEDED_SCENES, "the videos page", { onlyCards: true });
    await batchButton(page).click();
    await chooserRow(page, MONITOR).click();
    await confirmAction(page, MONITOR);

    const result = selectionResult(page, ONE_NOT_IN_WHISPARR);
    await expect(result).toBeVisible();

    await page.getByRole("link", { name: "Performers", exact: true }).first().click();
    await expect(page).toHaveURL(/\/performers/);
    // The address changes before the page does, and going back until then leaves no page.
    await expect(cardToggles(page)).toHaveCount(0);
    await page.goBack();
    await expect(cardToggles(page).first()).toBeVisible();
    await expect(result, "the result came back with the page").toBeHidden();
  });

  test.describe("with a metadata source that Whisparr can add scenes from", () => {
    test.use({ stashdbStub: true });

    test("one row adds the selected scene that Whisparr lacks, links the files of both, and downloads nothing", async ({
      page,
      baseUrl,
      connected,
      isolatedCove,
    }) => {
      const { api: coveApi, instance, run, studio, whisparr } = connected;
      const held = { remoteId: `cove-e2e-held-${run}`, destDir: `${WHISPARR_ROOT}/held` };
      const lacking = { remoteId: `cove-e2e-lacking-${run}`, destDir: `${WHISPARR_ROOT}/lacking` };
      const destName = "a name I chose 480p.mp4";
      await whisparr.seedEntity({
        kind: "scene",
        foreignId: held.remoteId,
        title: `Held ${run}`,
        monitored: false,
      });
      for (const { remoteId, destDir } of [held, lacking]) {
        const { id } = await ownFile({
          api: coveApi,
          isolatedCove,
          instanceContainer: whisparr.container,
          instanceMount: WHISPARR_ROOT,
          studio,
          destDir,
          destName,
          identity: { endpoint: STASHDB_ENDPOINT, remoteId },
        });
        // The library also has the sample file of the setup, which the search leaves out.
        const titled = await coveApi.put(`/api/videos/${String(id)}`, { title: `Synced ${run}` });
        expect(titled.ok, titled.text).toBe(true);
      }

      await visit(
        page,
        `${baseUrl}/videos?q=Synced%20${run}`,
        cardToggles(page).first(),
        "the videos page",
      );
      await selectFirstCards(page, SEEDED_SCENES, "the videos page", { onlyCards: true });
      await batchButton(page).click();
      const enqueued = page.waitForResponse(
        (response) => new URL(response.url()).pathname === BATCH_ROUTE,
      );
      await chooserRow(page, SYNC_MY_SCENES).click();
      const { jobId } = await (await enqueued).json();
      await followJob(coveApi, jobId, "the sync of the selected scenes");
      await expect(selectionResult(page, ONE_ADDED_AND_BOTH_LINKED)).toBeVisible();

      for (const { remoteId, destDir } of [held, lacking]) {
        const scene = await sceneResource(instance, remoteId);
        expect(scene?.monitored, `the instance monitors ${remoteId}`).toBe(false);
        await expectRecorded(
          instance,
          scene.id,
          [`${destDir}/${destName}`],
          `the instance has another file for ${remoteId}`,
        );
      }
      expect(searching(await commandNamesWhenIdle(instance))).toEqual([]);
    });
  });
});
