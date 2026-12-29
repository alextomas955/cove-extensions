// The library holds one scene Whisparr has, one it can add and one its metadata source does not
// know. Scenes are added unmonitored, and the monitor choice is applied afterwards.
import { expect } from "@cove-extensions/e2e";
import { pollUntil } from "@cove-extensions/e2e/poll";
import { visit } from "@cove-extensions/e2e/visit";

import { test } from "../../lib/connected-fixture.mjs";
import { extensionRoute, SETTINGS_PAGE_PATH, STASHDB_ENDPOINT } from "../../lib/contract.mjs";
import { followJob } from "../../lib/job-steps.mjs";
import { unknownSceneId } from "../../lib/provider-stub.mjs";
import { commandNamesWhenIdle, searching } from "../../lib/whisparr-instance.mjs";
import { seedCoveVideo } from "../../lib/whisparr-sync-fixtures.mjs";

// Typed by hand, because the wording is asserted.
const COUNT = "Count what would sync";
const RECOUNT = "Count again";
const SYNC_LIBRARY = "Sync library to Whisparr";
const ALSO_MONITOR = "Also monitor your scenes in Whisparr";

// One of the scenes with no identifier is the sample file the connected fixture seeds for the setup
// check.
const ALREADY_HELD_SCENES = 1;
const ADDABLE_SCENES = 1;
const UNKNOWN_SCENES = 1;
const UNIDENTIFIED_SCENES = 2;
const IDENTIFIED_SCENES = ALREADY_HELD_SCENES + ADDABLE_SCENES + UNKNOWN_SCENES;

// A run counts the linking after its scenes as one more.
const THE_LINKING = 1;

const PAGE_BUDGET_MS = 60_000;
const COUNT_BUDGET_MS = 180_000;
const RUN_BUDGET_MS = 240_000;

test.use({ stashdbStub: true });

/** Counts, and expects the page to show these figures and to announce them. */
async function expectCount(page, api, name, { notYetThere, alreadyThere }) {
  const started = page.waitForResponse(
    (response) =>
      new URL(response.url()).pathname === extensionRoute("sync/preview") &&
      response.request().method() === "POST",
    { timeout: PAGE_BUDGET_MS },
  );
  await page.getByRole("button", { name, exact: true }).click({ timeout: PAGE_BUDGET_MS });
  const { jobId } = await (await started).json();
  await followJob(api, jobId, "the count", { timeoutMs: COUNT_BUDGET_MS });
  await expect(
    page
      .getByRole("status")
      .getByText(
        `Count finished: ${String(notYetThere)} not yet in Whisparr, ${String(alreadyThere)} already in Whisparr, ${String(UNIDENTIFIED_SCENES)} skipped with no StashDB ID.`,
        { exact: true },
      ),
  ).toBeVisible();
  const figures = {
    "Not yet in Whisparr": notYetThere,
    "Already in Whisparr": alreadyThere,
    "Skipped, no StashDB ID": UNIDENTIFIED_SCENES,
  };
  for (const [label, figure] of Object.entries(figures)) {
    await expect(page.getByText(label, { exact: true }).locator("..")).toHaveText(
      new RegExp(String.raw`^${String(figure)}\s*${label}`),
    );
  }
}

/** @returns the run's own tallies */
async function syncAndWait(page, api) {
  await page.getByRole("button", { name: SYNC_LIBRARY, exact: true }).first().click();
  const confirm = page.getByRole("dialog", { name: SYNC_LIBRARY });
  await expect(confirm, "the sync control asked for no confirmation").toBeVisible({
    timeout: PAGE_BUDGET_MS,
  });
  const enqueued = page.waitForResponse(
    (response) => new URL(response.url()).pathname === extensionRoute("sync/run"),
    { timeout: PAGE_BUDGET_MS },
  );
  await confirm.getByRole("button", { name: SYNC_LIBRARY, exact: true }).click();
  const { jobId } = await (await enqueued).json();
  return await followJob(api, jobId, "the library run", { timeoutMs: RUN_BUDGET_MS });
}

const entitiesReached = (run) => run.entitiesApplied + run.entitiesRefused + run.entitiesPassedOver;

const rowsFor = async (instance, foreignId) =>
  ((await instance.get("/api/v5/movie")).json ?? []).filter((row) => row.foreignId === foreignId);

test("a library sync counts, offers, re-offers and monitors what the reader owns", async ({
  page,
  api,
  baseUrl,
  connected,
}) => {
  const { instance, run, studio, whisparr } = connected;

  const heldScene = `cove-e2e-held-scene-${run}`;
  await whisparr.seedEntity({
    kind: "scene",
    foreignId: heldScene,
    title: `Cove E2E Held Scene ${run}`,
    monitored: false,
  });

  const addedScene = `cove-e2e-added-scene-${run}`;
  const identified = [heldScene, addedScene, unknownSceneId(run)];
  for (const remoteId of identified) {
    await seedCoveVideo(api, {
      title: remoteId,
      studioId: studio.id,
      remoteIds: [{ endpoint: STASHDB_ENDPOINT, remoteId }],
    });
  }

  await seedCoveVideo(api, { title: `Unidentified ${run}`, studioId: studio.id });

  await visit(
    page,
    `${baseUrl}${SETTINGS_PAGE_PATH}`,
    page.getByRole("button", { name: new RegExp(`^(${COUNT}|${RECOUNT})$`) }),
    "the sync section",
  );

  await expectCount(page, api, COUNT, {
    notYetThere: ADDABLE_SCENES + UNKNOWN_SCENES,
    alreadyThere: ALREADY_HELD_SCENES,
  });

  const firstRun = await syncAndWait(page, api);

  expect(entitiesReached(firstRun), "the run did not reach every identified scene").toBe(
    IDENTIFIED_SCENES + THE_LINKING,
  );
  expect(
    firstRun.entitiesPassedOver,
    "the run did not recognise the scene the instance already holds",
  ).toBe(ALREADY_HELD_SCENES);
  expect(
    { applied: firstRun.entitiesApplied, refused: firstRun.entitiesRefused },
    "the instance did not take the one scene and refuse the other",
  ).toEqual({ applied: ADDABLE_SCENES + THE_LINKING, refused: UNKNOWN_SCENES });

  expect(
    (await rowsFor(instance, addedScene)).map((row) => row.monitored),
    "the instance does not hold the added scene once, unmonitored",
  ).toEqual([false]);

  expect(
    await rowsFor(instance, heldScene),
    "offering a scene the instance already held created a second row for it",
  ).toHaveLength(1);

  expect(
    (await rowsFor(instance, heldScene))[0]?.monitored,
    "the run monitored a scene the instance already held, with the monitor choice off",
  ).toBe(false);

  await expectCount(page, api, RECOUNT, {
    notYetThere: UNKNOWN_SCENES,
    alreadyThere: ALREADY_HELD_SCENES + ADDABLE_SCENES,
  });

  await page.getByRole("switch", { name: ALSO_MONITOR, exact: true }).click();
  const secondRun = await syncAndWait(page, api);
  expect(entitiesReached(secondRun), "the second run reached a different library").toBe(
    IDENTIFIED_SCENES + THE_LINKING,
  );

  for (const foreignId of [heldScene, addedScene]) {
    const monitored = await pollUntil(
      () => rowsFor(instance, foreignId),
      (rows) => rows[0]?.monitored === true,
      { timeoutMs: RUN_BUDGET_MS, intervalMs: 2000, label: `${foreignId} is monitored` },
    );
    expect(monitored, `another offer of ${foreignId} created a second row for it`).toHaveLength(1);
  }

  expect(
    searching(await commandNamesWhenIdle(instance)),
    "a run ran a command whose name says it searches",
  ).toEqual([]);
});
