// Counting a library, offering it to Whisparr, and offering it again, judged by the rows a real
// Whisparr holds afterwards.
//
// The instance resolves an add against its own metadata service, which the sealed container cannot
// reach, so it refuses both scenes it does not hold. The monitor choice is therefore seen only on
// the scene the instance already held. Scenes are added unmonitored, and the choice is applied
// afterwards. A search requested as part of an add would not show here either.
import { expect } from "@cove-extensions/e2e";
import { pollUntil } from "@cove-extensions/e2e/poll";

import { SPEC_BUDGET_MS, test } from "../../lib/connected-fixture.mjs";
import {
  EXTENSION_ID,
  extensionRoute,
  SETTINGS_PAGE_PATH,
  STASHDB_ENDPOINT,
} from "../../lib/contract.mjs";
import { hostJobs } from "../../lib/job-steps.mjs";
import { visit } from "../../lib/page-steps.mjs";
import { searching, whisparrActivity } from "../../lib/whisparr-instance.mjs";
import { seedCoveVideo } from "../../lib/whisparr-sync-fixtures.mjs";

// The shipped wording, typed by hand because it is asserted here.
const COUNT = "Count what would sync";
const RECOUNT = "Count again";
const SYNC_LIBRARY = "Sync library to Whisparr";
const ALSO_MONITOR = "Also monitor your scenes in Whisparr";
const NOT_YET_THERE = "Not yet in Whisparr";
const ALREADY_THERE = "Already in Whisparr";
const SKIPPED = "Skipped, no StashDB ID";

const SYNC_JOB_TYPE = `ext:${EXTENSION_ID}:sync-library`;

// One of the scenes with no identifier is the sample file the connected fixture seeds for the setup
// check.
const ALREADY_HELD_SCENES = 1;
const UNRESOLVABLE_SCENES = 2;
const UNIDENTIFIED_SCENES = 2;
const IDENTIFIED_SCENES = ALREADY_HELD_SCENES + UNRESOLVABLE_SCENES;

const PAGE_BUDGET_MS = 60_000;
const COUNT_BUDGET_MS = 180_000;
const RUN_BUDGET_MS = 240_000;

test.describe.configure({ timeout: SPEC_BUDGET_MS });

const countValue = (page, label) =>
  page.getByText(label, { exact: true }).locator("xpath=preceding-sibling::*[1]");

async function countAndRead(page, name) {
  await page.getByRole("button", { name, exact: true }).click();
  // The control carries a reason in its name while a count runs, so the bare name means it ended.
  await expect(
    page.getByRole("button", { name: RECOUNT, exact: true }),
    "the count never finished",
  ).toBeEnabled({ timeout: COUNT_BUDGET_MS });

  return {
    notYetThere: await countValue(page, NOT_YET_THERE).innerText(),
    alreadyThere: await countValue(page, ALREADY_THERE).innerText(),
    skipped: await countValue(page, SKIPPED).innerText(),
  };
}

/**
 * Confirms the dialog the sync control raises, waits for the run, and answers its own tallies.
 * `alreadyFinished` holds the ids of earlier runs and gains this one's.
 */
async function syncAndWait(page, api, alreadyFinished) {
  await page.getByRole("button", { name: SYNC_LIBRARY, exact: true }).first().click();
  const confirm = page.getByRole("dialog", { name: SYNC_LIBRARY });
  await expect(confirm, "the sync control asked for no confirmation").toBeVisible({
    timeout: PAGE_BUDGET_MS,
  });
  await confirm.getByRole("button", { name: SYNC_LIBRARY, exact: true }).click();

  const ended = (
    await pollUntil(
      async () => {
        return (await hostJobs(api)).filter(
          (job) =>
            job?.type === SYNC_JOB_TYPE &&
            !alreadyFinished.has(job.id) &&
            /completed|failed|cancelled/i.test(String(job.status)),
        );
      },
      (jobs) => jobs.length > 0,
      { timeoutMs: RUN_BUDGET_MS, intervalMs: 2000, label: "a library run to finish" },
    )
  )[0];
  alreadyFinished.add(ended.id);

  expect(
    String(ended.status).toLowerCase(),
    `the run did not complete: ${JSON.stringify(ended)}`,
  ).toBe("completed");

  const reported = (await api.get(extensionRoute(`job-status/${String(ended.id)}`))).json;
  expect(reported?.error ?? null, `the run faulted: ${String(reported?.error)}`).toBeNull();
  return reported;
}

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

  const identified = [heldScene, `cove-e2e-unheld-a-${run}`, `cove-e2e-unheld-b-${run}`];
  for (const remoteId of identified) {
    await seedCoveVideo(api, {
      title: remoteId,
      studioId: studio.id,
      remoteIds: [{ endpoint: STASHDB_ENDPOINT, remoteId }],
    });
  }

  await seedCoveVideo(api, { title: `Unidentified ${run}`, studioId: studio.id });

  const before = await whisparrActivity(instance);

  await visit(
    page,
    baseUrl,
    SETTINGS_PAGE_PATH,
    page.getByRole("button", { name: new RegExp(`^(${COUNT}|${RECOUNT})$`) }),
    "the sync section",
    { budgetMs: PAGE_BUDGET_MS },
  );

  const counted = await countAndRead(page, COUNT);
  expect(counted, "the count disagreed with the library this test seeded").toEqual({
    notYetThere: String(UNRESOLVABLE_SCENES),
    alreadyThere: String(ALREADY_HELD_SCENES),
    skipped: String(UNIDENTIFIED_SCENES),
  });

  const finished = new Set();
  const firstRun = await syncAndWait(page, api, finished);

  expect(firstRun?.entitiesTotal, "the run did not reach every identified scene").toBe(
    IDENTIFIED_SCENES,
  );
  expect(
    firstRun?.entitiesPassedOver,
    "the run did not recognise the scene the instance already holds",
  ).toBe(ALREADY_HELD_SCENES);
  expect(
    { applied: firstRun?.entitiesApplied, refused: firstRun?.entitiesRefused },
    "the instance no longer refuses exactly the two scenes it cannot resolve",
  ).toEqual({ applied: 0, refused: UNRESOLVABLE_SCENES });

  expect(
    await rowsFor(instance, heldScene),
    "offering a scene the instance already held created a second row for it",
  ).toHaveLength(1);

  expect(
    (await rowsFor(instance, heldScene))[0]?.monitored,
    "the run monitored a scene the instance already held, with the monitor choice off",
  ).toBe(false);

  expect(
    await countAndRead(page, RECOUNT),
    "the second count disagrees with a run that registered nothing",
  ).toEqual(counted);

  await page.getByRole("switch", { name: ALSO_MONITOR, exact: true }).click();
  const secondRun = await syncAndWait(page, api, finished);
  expect(secondRun?.entitiesTotal, "the second run reached a different library").toBe(
    IDENTIFIED_SCENES,
  );

  const monitored = await pollUntil(
    () => rowsFor(instance, heldScene),
    (rows) => rows[0]?.monitored === true,
    {
      timeoutMs: RUN_BUDGET_MS,
      intervalMs: 2000,
      label: "the scene the instance already held is monitored",
    },
  );
  expect(
    monitored,
    "a third offer of the scene the instance already held created a second row for it",
  ).toHaveLength(1);

  const after = await whisparrActivity(instance);
  expect(searching(after.commandNames), "a run ran a command whose name says it searches").toEqual(
    searching(before.commandNames),
  );
});
