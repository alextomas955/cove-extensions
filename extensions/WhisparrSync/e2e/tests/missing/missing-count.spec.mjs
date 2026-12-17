// Cove's own pager over a list read from a real Whisparr.
import { randomUUID } from "node:crypto";

import { expect, seedCoveStudio, SPEC_BUDGET_MS, test } from "../../lib/connected-fixture.mjs";
import { STASHDB_ENDPOINT } from "../../lib/contract.mjs";
import { missingCards, missingTab, visit } from "../../lib/steps.mjs";

/** The server's own page size. */
const PAGE_SIZE = 40;
const SCENES_ON_THE_LAST_PAGE = 5;

const CATALOGUE_BUDGET_MS = 90_000;

test.describe.configure({ timeout: SPEC_BUDGET_MS });
test.use({ stashdbStub: true });

test("the pager turns to new scenes and ends on the page that holds the last of them", async ({
  page,
  baseUrl,
  connected,
}) => {
  const { api, run, whisparr } = connected;

  const remoteId = randomUUID();
  const studio = await seedCoveStudio(api, {
    name: `Paged Studio ${run}`,
    remoteIds: [{ endpoint: STASHDB_ENDPOINT, remoteId }],
  });
  await whisparr.seedEntity({ kind: "studio", foreignId: remoteId, title: studio.name });
  await whisparr.seedScenes({
    scenes: Array.from({ length: PAGE_SIZE * 3 + SCENES_ON_THE_LAST_PAGE }, (_, index) => ({
      foreignId: `${remoteId}-${String(index)}`,
      title: `Scene ${String(index).padStart(3, "0")} ${run}`,
    })),
    studioForeignId: remoteId,
    studioTitle: studio.name,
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
