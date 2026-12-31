// @ts-check
// The Studio filter of a performer's Missing tab, inside Cove's own filter dialog. Each page of
// scenes is answered here, so no Whisparr is started.
import { randomUUID } from "node:crypto";

import { expect } from "@cove-extensions/e2e";
import { visit } from "@cove-extensions/e2e/visit";

import {
  missingCard,
  missingPage,
  SETUP_READY,
  YEAR,
} from "../../../src/WhisparrSync.Ui/src/common/lib/testAnswers.ts";
import {
  MISSING_CLEAR_FILTERS,
  noStudioHasName,
  studiosShown,
} from "../../../src/WhisparrSync.Ui/src/missing/missingCopy.ts";
import { missingCards, missingTab } from "../../lib/page-steps.mjs";
import { answerRoute } from "../../lib/scripted-routes.mjs";
import { seedCovePerformer, test } from "../../lib/whisparr-sync-fixtures.mjs";

/** @import { ApiClient, Page } from "@cove-extensions/e2e" */

// More studios than the dialog has room for, so that its list has to scroll.
const PLACES = ["Alder", "Birch", "Cedar", "Harbour", "Meadow", "Orchard", "Ridge", "Willow"];
const KINDS = ["Films", "House", "Media", "Pictures", "Shorts", "Studio"];
const studioNames = [
  ...PLACES.flatMap((place) => KINDS.map((kind) => `${place} ${kind}`)),
  "North Quay Pictures",
  "Northfield Shorts",
  "Northwind Films",
].sort();
const studioId = (/** @type {string} */ name) => name.toLowerCase().replaceAll(" ", "-");
const STUDIO = {
  key: "studio",
  label: "Studio",
  values: studioNames.map((name) => ({ value: studioId(name), label: name })),
};

const SCENES = [
  { title: "The Ridge Path at Dawn", studioName: "Northwind Films" },
  { title: "Corner Window", studioName: "Northwind Films" },
  { title: "Lamps on a Pier", studioName: "Alder Films" },
].map((scene) => missingCard({ providerSceneId: randomUUID(), ...scene }));

/**
 * Opens the tab of a performer, answered as the server filters it.
 *
 * @param {Page} page
 * @param {string} baseUrl
 * @param {ApiClient} api
 */
async function openTheTab(page, baseUrl, api) {
  const performer = await seedCovePerformer(api, { name: `Performer ${randomUUID().slice(0, 8)}` });
  await answerRoute(page, "GET", "setup", () => SETUP_READY);
  await answerRoute(page, "GET", `entity/performer/${String(performer.id)}/missing`, (query) => {
    const filters = query.get("filters");
    const cards = SCENES.filter(
      ({ studioName }) => filters === null || filters === `studio:${studioId(studioName ?? "")}`,
    );
    return missingPage({ cards, catalogueSize: cards.length, facets: [STUDIO, YEAR] });
  });
  await visit(
    page,
    `${baseUrl}/performer/${String(performer.id)}`,
    missingTab(page),
    "the performer detail page",
  );
  await missingTab(page).click();
  await expect(missingCards(page)).toHaveCount(SCENES.length);
}

/** @param {Page} page */
function filterDialog(page) {
  const dialog = page.getByRole("dialog");
  /** @param {string} name */
  const studio = (name) => dialog.getByRole("option", { name, exact: true });
  return {
    dialog,
    studio,
    search: dialog.getByRole("combobox", { name: "Studio", exact: true }),
    apply: dialog.getByRole("button", { name: "Apply", exact: true }),
    open: async () => {
      await page.getByRole("button", { name: /^Filters/ }).click();
      await dialog.getByRole("tab", { name: "Studio", exact: true }).click();
    },
  };
}

test("a studio is found by its name with the keyboard, applied, shown again and removed", async ({
  page,
  baseUrl,
  api,
}) => {
  await openTheTab(page, baseUrl, api);
  const { dialog, studio, search, apply, open } = filterDialog(page);

  await open();
  await expect(dialog.getByText(studiosShown(null, studioNames.length))).toBeVisible();
  await expect(studio("Willow Studio")).not.toBeInViewport();

  await search.fill("norhtwind");
  await expect(dialog.getByText(noStudioHasName("norhtwind"))).toBeVisible();
  await search.fill("north");
  await expect(dialog.getByRole("option")).toHaveText([
    "North Quay Pictures",
    "Northfield Shorts",
    "Northwind Films",
  ]);
  await search.press("ArrowDown");
  await search.press("ArrowDown");
  await search.press("Enter");
  await expect(studio("Northwind Films")).toHaveAttribute("aria-selected", "true");
  await expect(studio("Northwind Films")).toBeInViewport({ ratio: 1 });
  await expect(missingCards(page)).toHaveCount(SCENES.length);
  await apply.click();

  await expect(missingCards(page)).toHaveCount(2);
  const chip = page.getByRole("button", { name: "Edit filter: Studio", exact: true });
  await expect(chip).toHaveText("Studio:= Northwind Films");

  await chip.click();
  await expect(studio("Northwind Films")).toBeInViewport({ ratio: 1 });
  await dialog.getByRole("button", { name: "Cancel", exact: true }).click();

  await page.getByRole("button", { name: "Remove filter: Studio", exact: true }).click();
  await expect(missingCards(page)).toHaveCount(SCENES.length);
});

test("in a narrow window a studio is chosen with a press, and a studio with no scene left can be cleared", async ({
  page,
  baseUrl,
  api,
}) => {
  await page.setViewportSize({ width: 390, height: 844 });
  await openTheTab(page, baseUrl, api);
  const { studio, apply, open } = filterDialog(page);

  await open();
  await studio("Willow Studio").scrollIntoViewIfNeeded();
  await studio("Willow Studio").click();
  await expect(studio("Willow Studio")).toHaveAttribute("aria-selected", "true");
  await expect(apply).toBeInViewport({ ratio: 1 });
  await apply.click();

  await expect(missingCards(page)).toHaveCount(0);
  await expect(page.getByRole("button", { name: "Edit filter: Studio" })).toHaveText(
    "Studio:= Willow Studio",
  );
  await page.getByRole("button", { name: MISSING_CLEAR_FILTERS, exact: true }).click();
  await expect(missingCards(page)).toHaveCount(SCENES.length);
});
