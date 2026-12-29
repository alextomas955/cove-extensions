// Cove resolves each surface by exact string and renders nothing, with no error, when a name
// differs, so only a browser reports one that never appears.
import { randomUUID } from "node:crypto";

import { expect } from "@cove-extensions/e2e";

import { test } from "../../lib/connected-fixture.mjs";
import { STASHDB_ENDPOINT } from "../../lib/contract.mjs";
import {
  cardBadges,
  entityCards,
  libraryStatusToggle,
  openLibraryPage,
  videoCards,
} from "../../lib/page-steps.mjs";
import {
  seedCovePerformer,
  seedCoveStudio,
  seedCoveVideo,
  seedScene,
} from "../../lib/whisparr-sync-fixtures.mjs";

// Typed by hand, because the wording is asserted.
const HIDE_STATUS = "Hide Whisparr status";
const NO_PLACE_FOR_A_BADGE = "Select Grid to see Whisparr status on the cards.";
const ON_THIS_PAGE = "On this page";

const BADGE_BUDGET_MS = 90_000;

/** The figures as a screen reader hears them. */
const announcedCounts = (page) => page.getByRole("status").filter({ hasText: ON_THIS_PAGE });

/** What a user sees. Playwright also finds the copy for a screen reader, one pixel in size. */
const drawnText = (page, text) =>
  page
    .getByText(text, { exact: true })
    .and(page.locator(':not([role="status"], [role="status"] *)'));

async function expectState(cards, name, state) {
  const chip = cardBadges(cards.filter({ hasText: name })).getByText(state, { exact: true });
  await expect(chip, `"${name}" does not read "${state}"`).toBeVisible({
    timeout: BADGE_BUDGET_MS,
  });
}

// Nothing here sends what the setup check gates, and the row counts only the cards seeded below.
test.use({ setupReady: false });

test.describe("library status", () => {
  test("each library page shows what Whisparr holds for its cards", async ({
    page,
    baseUrl,
    connected,
  }) => {
    const { api, studioName, whisparr } = connected;

    const monitored = await seedScene(api, "Held scene", { whisparr, monitored: true });
    const unheld = await seedScene(api, "Unheld scene");
    const excluded = await seedScene(api, "Barred scene");
    const exclusion = await whisparr.api.post("/api/v5/exclusions", {
      foreignId: excluded.remoteId,
      movieTitle: excluded.title,
      movieYear: 0,
    });
    expect(exclusion.status, `the exclusion answered: ${exclusion.text}`).toBeLessThan(300);
    const unlinked = await seedCoveVideo(api, { title: "Scene with no identifier" });

    const unlinkedStudio = await seedCoveStudio(api, { name: "Studio with no identifier" });

    const performerId = randomUUID();
    await whisparr.seedEntity({
      kind: "performer",
      foreignId: performerId,
      title: "Held performer",
      monitored: true,
    });
    const performer = await seedCovePerformer(api, {
      name: "Held performer",
      remoteIds: [{ endpoint: STASHDB_ENDPOINT, remoteId: performerId }],
    });

    await test.step("videos", async () => {
      await openLibraryPage(page, baseUrl, "/videos", videoCards(page));
      await expect(cardBadges(page), "a badge was drawn before the press").toHaveCount(0);
      await expect(announcedCounts(page), "the counts were drawn before the press").toHaveCount(0);

      await libraryStatusToggle(page).click();
      await expectState(videoCards(page), monitored.title, "Monitored");
      await expectState(videoCards(page), unheld.title, "Not added");
      await expectState(videoCards(page), excluded.title, "Excluded");
      await expectState(videoCards(page), unlinked.title, "No usable ID");

      for (const state of ["Monitored", "Not added", "Excluded", "No usable ID"]) {
        await expect(announcedCounts(page)).toContainText(new RegExp(String.raw`1\s*${state}`));
        // The whole text of a figure, because a card can end with the same words.
        const drawn = new RegExp(String.raw`^1\s*${state}$`);
        await expect(drawnText(page, drawn)).toBeVisible();
      }
      await expect(drawnText(page, ON_THIS_PAGE)).toBeVisible();
    });

    // The browser keeps the badges on from one page to the next, so no later page is pressed.
    await test.step("studios, where only the grid has a place for a badge", async () => {
      await openLibraryPage(page, baseUrl, "/studios", entityCards(page));
      await expectState(entityCards(page), studioName, "Unmonitored");
      await expectState(entityCards(page), unlinkedStudio.name, "No usable ID");
      await expect(drawnText(page, ON_THIS_PAGE), "the studios page drew no counts").toBeVisible();

      for (const mode of ["List", "Tagger"]) {
        await page.getByRole("button", { name: mode, exact: true }).click();
        await expect(cardBadges(page), `a badge was drawn in ${mode}`).toHaveCount(0);
        await expect(
          libraryStatusToggle(page),
          `the control does not say why ${mode} shows no badge`,
        ).toHaveAttribute("aria-label", `${HIDE_STATUS}. ${NO_PLACE_FOR_A_BADGE}`);
        await expect(
          drawnText(page, NO_PLACE_FOR_A_BADGE),
          `the row does not say why ${mode} shows no badge`,
        ).toBeVisible();
      }

      await page.getByRole("button", { name: "Grid", exact: true }).click();
      await expectState(entityCards(page), studioName, "Unmonitored");
      await expect(libraryStatusToggle(page)).toHaveAttribute("aria-label", HIDE_STATUS);
    });

    await test.step("performers, until the control is pressed again", async () => {
      await openLibraryPage(page, baseUrl, "/performers", entityCards(page));
      await expectState(entityCards(page), performer.name, "Monitored");
      await expect(
        drawnText(page, ON_THIS_PAGE),
        "the performers page drew no counts",
      ).toBeVisible();

      await libraryStatusToggle(page).click();
      await expect(cardBadges(page), "a badge outlived the control").toHaveCount(0);
      await expect(announcedCounts(page), "the counts outlived the badges").toHaveCount(0);
    });
  });
});
