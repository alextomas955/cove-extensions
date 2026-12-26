// The Whisparr button on the videos selection bar, in a real Cove against a real Whisparr.
//
// The host matches an action's declared entity types against the spelling its own selection bar
// passes, which is singular for videos, and resolves the action's handler by exact string. It draws
// or does nothing, with no error, when either differs.
import { attemptUntil } from "@cove-extensions/e2e/poll";
import { randomUUID } from "node:crypto";

import { expect, seedCoveVideo, SPEC_BUDGET_MS, test } from "../../lib/connected-fixture.mjs";
import {
  EXTENSION_ID,
  extensionRoute,
  SETTLE_DWELL_MS,
  STASHDB_ENDPOINT,
} from "../../lib/contract.mjs";
import {
  cardToggles,
  chooserPanel,
  confirmAction,
  hostJobs,
  selectFirstCards,
  visit,
} from "../../lib/steps.mjs";
import { searching, whisparrActivity } from "../../lib/whisparr-instance.mjs";

// The shipped wording, typed by hand because it is asserted here.
const BATCH_BUTTON_LABEL = "Whisparr";
const MONITOR = "Monitor";

const BATCH_ROUTE = extensionRoute("scenes/batch");
const SCENE_BATCH_JOB_TYPE = `ext:${EXTENSION_ID}:scene-batch`;

const SEEDED_SCENES = 2;

const BATCH_BUTTON_BUDGET_MS = 60_000;
const ENQUEUE_BUDGET_MS = 60_000;
const JOB_BUDGET_MS = 120_000;
const ROW_BUDGET_MS = 20_000;

test.describe.configure({ timeout: SPEC_BUDGET_MS });

const batchButton = (page) => page.getByRole("button", { name: BATCH_BUTTON_LABEL, exact: true });

const selectedCards = (page) => page.getByRole("button", { name: "Deselect item", exact: true });

const chooserRow = (page, name) =>
  chooserPanel(page, SEEDED_SCENES).getByRole("menuitem", { name, exact: true });

/**
 * Seeds one unmonitored scene on both sides. The instance's entry is written into its own datastore,
 * because an add through its API resolves the identifier against the vendor's metadata service.
 */
async function seedScene(coveApi, whisparr, index) {
  const remoteId = randomUUID();
  const title = `Batch scene ${String(index)}`;
  await whisparr.seedEntity({ kind: "scene", foreignId: remoteId, title, monitored: false });
  await seedCoveVideo(coveApi, { title, remoteIds: [{ endpoint: STASHDB_ENDPOINT, remoteId }] });
  return remoteId;
}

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

    const remoteIds = [];
    for (let index = 0; index < SEEDED_SCENES; index++) {
      remoteIds.push(await seedScene(coveApi, whisparr, index));
    }

    await visit(page, baseUrl, "/videos", cardToggles(page).first(), "the videos page");
    await selectFirstCards(page, SEEDED_SCENES, "the videos page");
    await expect(
      batchButton(page),
      `the videos selection bar carries no "${BATCH_BUTTON_LABEL}" button`,
    ).toBeVisible({ timeout: BATCH_BUTTON_BUDGET_MS });

    await batchButton(page).click();
    await expect(chooserPanel(page, SEEDED_SCENES)).toBeVisible({ timeout: ROW_BUDGET_MS });
    await page.keyboard.press("Escape");
    await expect(chooserPanel(page, SEEDED_SCENES)).toBeHidden();
    expect(batchRequests, "cancelling reached the batch route").toEqual([]);
    await expect(selectedCards(page), "cancelling cleared the selection").toHaveCount(
      SEEDED_SCENES,
    );

    await batchButton(page).click();
    const enqueued = page.waitForResponse(
      (response) => new URL(response.url()).pathname === BATCH_ROUTE,
      { timeout: ENQUEUE_BUDGET_MS },
    );
    await chooserRow(page, MONITOR).click({ timeout: ROW_BUDGET_MS });
    await confirmAction(page, MONITOR);
    expect((await enqueued).status(), "the batch route refused the run").toBeLessThan(400);

    const {
      settled,
      value: runs,
      note,
    } = await attemptUntil(
      async (_signal, record) => {
        const batch = (await hostJobs(coveApi)).filter((job) => job.type === SCENE_BATCH_JOB_TYPE);
        record(JSON.stringify(batch));
        return batch.some((job) => job.status === "completed") ? { value: batch } : null;
      },
      { timeoutMs: JOB_BUDGET_MS, intervalMs: 1_000, label: "scene batch job" },
    );
    expect(settled, `no scene batch run completed; the host last held ${note}`).toBe(true);
    expect(batchRequests, "one press did not send exactly one request").toEqual(["POST"]);
    expect(runs, "one press did not start exactly one run").toHaveLength(1);
    expect(runs[0]).toMatchObject({
      unitsTotal: SEEDED_SCENES,
      unitsSucceeded: SEEDED_SCENES,
      unitsFailed: 0,
      unitsSkipped: 0,
    });

    for (const remoteId of remoteIds) {
      const held = await instance.get(`/api/v5/movie?stashId=${encodeURIComponent(remoteId)}`);
      expect(held.json[0]?.monitored, `the instance does not monitor ${remoteId}`).toBe(true);
    }

    // A command the instance has not started yet reads the same as one it never will.
    await page.waitForTimeout(SETTLE_DWELL_MS);
    const { commandNames } = await whisparrActivity(instance);
    expect(searching(commandNames), "monitoring the selection started a search").toEqual([]);
  });
});
