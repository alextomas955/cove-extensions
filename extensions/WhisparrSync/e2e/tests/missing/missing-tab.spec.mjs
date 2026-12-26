// The Missing tab in a real Cove over a real Whisparr: the pages that carry it, what each of its
// requests leaves on the instance, and Cove's own pager over its list.
import { randomUUID } from "node:crypto";

import { expect } from "@cove-extensions/e2e";

import { ADD_ALL_SCENES_TO_WHISPARR } from "../../../src/WhisparrSync.Ui/src/missing/missingCopy.ts";
import { SPEC_BUDGET_MS, test } from "../../lib/connected-fixture.mjs";
import { missingCards, missingTab, visit } from "../../lib/page-steps.mjs";
import { whisparrEntity } from "../../lib/whisparr-instance.mjs";
import { seedCovePerformer, seedHeldStudio } from "../../lib/whisparr-sync-fixtures.mjs";

/** The server's own page size. */
const PAGE_SIZE = 40;
const SCENES_ON_THE_LAST_PAGE = 5;

const CATALOGUE_BUDGET_MS = 90_000;
const GESTURE_BUDGET_MS = 60_000;

test.describe.configure({ timeout: SPEC_BUDGET_MS });
// The source counts the studio's scenes, and Add all scenes to Whisparr is offered only while it
// counts more than Whisparr has.
test.use({ stashdbStub: true });

/** Whether the instance monitors each of `scenes`, in their order. */
async function monitoredOnInstance(instance, scenes) {
  const { json } = await instance.get("/api/v5/movie");
  return scenes.map(({ foreignId }) => json.find((held) => held.stashId === foreignId)?.monitored);
}

test("the tab is on the studio and performer pages, and its presses reach the instance", async ({
  page,
  baseUrl,
  connected,
}) => {
  const { api, instance, run, whisparr } = connected;

  // An identifier the real source does not know, so the read that Add all scenes to Whisparr starts
  // brings in nothing.
  const remoteId = randomUUID();
  const { studio, catalogue } = await seedHeldStudio(api, whisparr, {
    name: `Held Studio ${run}`,
    remoteId,
    sceneCount: 3,
  });
  const performer = await seedCovePerformer(api, { name: `Performer ${run}` });

  await visit(
    page,
    baseUrl,
    `/performer/${String(performer.id)}`,
    missingTab(page),
    "the performer detail page",
  );
  await visit(
    page,
    baseUrl,
    `/studio/${String(studio.id)}`,
    missingTab(page),
    "the studio detail page",
  );
  await missingTab(page).click();
  const cards = missingCards(page);
  await expect(cards).toHaveCount(catalogue.length, { timeout: CATALOGUE_BUDGET_MS });
  const cardOf = (scene) => cards.filter({ hasText: scene.title });
  for (const scene of catalogue) {
    await expect(cardOf(scene).getByText("Unmonitored", { exact: true })).toBeVisible();
  }

  // One card.
  const [pressed, ...others] = catalogue;
  await cardOf(pressed)
    .getByRole("button", { name: /^Monitor / })
    .click();
  await expect
    .poll(() => monitoredOnInstance(instance, catalogue), { timeout: GESTURE_BUDGET_MS })
    .toEqual([true, false, false]);
  await expect(cardOf(pressed).getByText("Monitored", { exact: true })).toBeVisible();

  // The other two, as one run.
  for (const scene of others) {
    await cardOf(scene)
      .getByRole("button", { name: `Select ${scene.title}` })
      .click();
  }
  await page.getByRole("button", { name: "Monitor", exact: true }).click();
  await page.getByRole("dialog").getByRole("button", { name: "Monitor", exact: true }).click();
  await expect
    .poll(() => monitoredOnInstance(instance, catalogue), { timeout: GESTURE_BUDGET_MS })
    .toEqual([true, true, true]);
  await expect(page.getByText(/^\d+ selected$/)).toHaveCount(0);

  // Every scene of the studio. The second flag is what keeps Whisparr from wanting them all.
  const studioFlags = async () => {
    const held = await whisparrEntity(instance, "studio", remoteId);
    return { monitored: held?.monitored, newItems: held?.whisparrMonitorNewItems };
  };
  expect(await studioFlags()).toEqual({ monitored: false, newItems: true });
  await page.getByRole("button", { name: ADD_ALL_SCENES_TO_WHISPARR, exact: true }).click();
  await expect
    .poll(studioFlags, { timeout: GESTURE_BUDGET_MS })
    .toEqual({ monitored: true, newItems: false });
});

test("the pager turns to new scenes and ends on the page that holds the last of them", async ({
  page,
  baseUrl,
  connected,
}) => {
  const { api, run, whisparr } = connected;

  const { studio } = await seedHeldStudio(api, whisparr, {
    name: `Paged Studio ${run}`,
    remoteId: randomUUID(),
    sceneCount: PAGE_SIZE * 3 + SCENES_ON_THE_LAST_PAGE,
  });

  await visit(
    page,
    baseUrl,
    `/studio/${String(studio.id)}`,
    missingTab(page),
    "the studio detail page",
  );
  await missingTab(page).click();
  const cards = missingCards(page);
  await expect(cards).toHaveCount(PAGE_SIZE, { timeout: CATALOGUE_BUDGET_MS });
  const firstTitle = await cards.first().getByRole("heading").innerText();

  const next = page.getByRole("button", { name: "Next page" }).first();
  await next.click();
  await expect(cards.filter({ hasText: firstTitle })).toHaveCount(0);
  await expect(cards).toHaveCount(PAGE_SIZE);

  await page.getByRole("button", { name: "Last page" }).first().click();
  await expect(cards).toHaveCount(SCENES_ON_THE_LAST_PAGE);
  await expect(next).toBeDisabled();
});
