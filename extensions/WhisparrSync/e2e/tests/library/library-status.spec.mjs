// The status the library pages draw on their cards and above them, in a real Cove against a real
// Whisparr. The host resolves each surface by exact string and renders nothing, with no error, when
// a name differs, so only a browser reports one that never appears.
import { randomUUID } from "node:crypto";

import {
  expect,
  seedCovePerformer,
  seedCoveStudio,
  seedCoveVideo,
  SPEC_BUDGET_MS,
  test,
} from "../../lib/connected-fixture.mjs";
import { extensionRoute, STASHDB_ENDPOINT } from "../../lib/contract.mjs";
import { visit } from "../../lib/steps.mjs";

// The shipped sentences, typed by hand because their wording is asserted here.
const SHOW_STATUS = "Show Whisparr status";
const HIDE_STATUS = "Hide Whisparr status";
const COULD_NOT_BE_READ = "Cove could not reach Whisparr. Check that Whisparr is running.";
const NO_PLACE_FOR_A_BADGE =
  "Cards show a Whisparr status only in Grid mode. Select Grid to see it.";
const COUNTS_ARE_FOR_THIS_PAGE = "These counts are for this page only.";
const TRY_AGAIN = "Try again";
const NOT_LINKED_SCENE_REASON =
  'Cove has no usable StashDB ID for this scene. Whisparr finds scenes only by StashDB ID. Check the IDs under "Remote IDs" on the video\'s Edit tab.';

const STUDIO_STATUS_ROUTE = extensionRoute("library/studio/status");
const SCENE_STATUS_ROUTE = extensionRoute("library/video/status");
const SETUP_READ_AGAIN_ROUTE = extensionRoute("setup/read-again");

// More than one rendered window holds. A last row of one card can mount alone, and one card alone is
// one request, so no grid column count leaves a single card in the last row.
const SEEDED_CARDS = 48;
const SCROLL_STEPS = 8;

const GRID_BUDGET_MS = 60_000;
const BADGE_BUDGET_MS = 90_000;
const WINDOW_SETTLE_BUDGET_MS = 30_000;

/** How long a second request is watched for once the first was answered. */
const REPEAT_WINDOW_MS = 1_000;

test.describe.configure({ timeout: SPEC_BUDGET_MS });

// A reason follows the control's name when there is one, so the match is anchored at the front.
const statusToggle = (page) =>
  page.getByRole("button", { name: new RegExp(`^(${SHOW_STATUS}|${HIDE_STATUS})`) });

// The host keeps an empty box on each grid card for a badge that draws nothing.
const badges = (scope) => scope.locator(".card-extension").filter({ hasText: /\S/ });
const entityCards = (page) => page.locator(".entity-card");
const videoCards = (page) => page.locator(".video-card");
// The row states its scope beside the figures, and the live copy of it is not a span.
const statusRow = (page) =>
  page.locator(`span:text-is("${COUNTS_ARE_FOR_THIS_PAGE}")`).locator("xpath=ancestor::div[1]");
const cardTitles = (page) => videoCards(page).locator(".card-title").allInnerTexts();

async function openList(page, baseUrl, path, cards) {
  await visit(page, baseUrl, path, cards.first(), path);
  await expect(statusToggle(page), `${path} drew no Whisparr status control`).toBeVisible({
    timeout: GRID_BUDGET_MS,
  });
}

/** Asserts that the card named `name` reads `state`, with a mark so it does not rest on colour. */
async function expectState(cards, name, state) {
  const chip = badges(cards.filter({ hasText: name })).getByText(state, { exact: true });
  await expect(chip, `"${name}" does not read "${state}"`).toBeVisible({
    timeout: BADGE_BUDGET_MS,
  });
  await expect(chip.locator("svg"), `the "${state}" chip carries no mark`).toHaveCount(1);
}

/** The Cove ids each request to `route` asked about, one entry per request. */
function watchAsked(page, route) {
  const asked = [];
  page.on("request", (request) => {
    if (new URL(request.url()).pathname === route) asked.push(request.postDataJSON().coveIds);
  });
  return asked;
}

/** Presses the control and waits until the first status read it caused was answered. */
async function showStatus(page, route) {
  const answered = page.waitForResponse((response) => new URL(response.url()).pathname === route);
  await statusToggle(page).click();
  await answered;
}

/** Points the extension at an address nothing answers, with no instance started. */
async function connectNothing(api) {
  const saved = await api.put(extensionRoute("settings"), {
    connection: {
      address: "http://127.0.0.1:6969",
      keyWrite: "replace",
      apiKey: "0e2e0e2e0e2e0e2e0e2e0e2e0e2e0e2e",
    },
  });
  expect(saved.status, `PUT settings answered: ${saved.text}`).toBe(200);
}

/** Seeds one Cove video carrying an identifier, and answers with its title and that identifier. */
async function seedScene(api, label) {
  const remoteId = randomUUID();
  const title = `${label} ${remoteId.slice(0, 8)}`;
  await seedCoveVideo(api, { title, remoteIds: [{ endpoint: STASHDB_ENDPOINT, remoteId }] });
  return { title, remoteId };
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

    const monitored = await seedScene(api, "Held scene");
    await whisparr.seedEntity({
      kind: "scene",
      foreignId: monitored.remoteId,
      title: monitored.title,
      monitored: true,
    });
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
      await openList(page, baseUrl, "/videos", videoCards(page));
      await expect(badges(page), "a badge was drawn before the press").toHaveCount(0);
      await expect(statusRow(page), "the counts were drawn before the press").toHaveCount(0);

      await statusToggle(page).click();
      await expectState(videoCards(page), monitored.title, "Monitored");
      await expectState(videoCards(page), unheld.title, "Not added");
      await expectState(videoCards(page), excluded.title, "Excluded");
      await expectState(videoCards(page), unlinked.title, "No usable ID");

      for (const count of [/1\s*Monitored/, /1\s*Not added/, /1\s*Excluded/, /1\s*No usable ID/]) {
        await expect(statusRow(page)).toContainText(count);
      }

      // The fix is reachable without a pointer: the chip takes focus and is described by it.
      const notLinked = badges(videoCards(page).filter({ hasText: unlinked.title })).locator(
        "[tabindex='0']",
      );
      await notLinked.focus();
      await expect(notLinked).toBeFocused();
      await expect(notLinked).toHaveAccessibleDescription(NOT_LINKED_SCENE_REASON);
    });

    // The browser keeps the badges on from one page to the next, so no later page is pressed.
    await test.step("studios, where only the grid has a place for a badge", async () => {
      await openList(page, baseUrl, "/studios", entityCards(page));
      await expectState(entityCards(page), studioName, "Unmonitored");
      await expectState(entityCards(page), unlinkedStudio.name, "No usable ID");
      await expect(statusRow(page), "the studios page drew no counts").toBeVisible();

      for (const mode of ["List", "Tagger"]) {
        await page.getByRole("button", { name: mode, exact: true }).click();
        await expect(badges(page), `a badge was drawn in ${mode}`).toHaveCount(0);
        await expect(
          statusToggle(page),
          `the control does not say why ${mode} shows no badge`,
        ).toHaveAttribute("aria-label", `${HIDE_STATUS}. ${NO_PLACE_FOR_A_BADGE}`);
        await expect(
          page.locator(`span:text-is("${NO_PLACE_FOR_A_BADGE}")`),
          `the row does not say why ${mode} shows no badge`,
        ).toBeVisible();
      }

      await page.getByRole("button", { name: "Grid", exact: true }).click();
      await expectState(entityCards(page), studioName, "Unmonitored");
      await expect(statusToggle(page)).toHaveAttribute("aria-label", HIDE_STATUS);
    });

    await test.step("performers, until the control is pressed again", async () => {
      await openList(page, baseUrl, "/performers", entityCards(page));
      await expectState(entityCards(page), performer.name, "Monitored");
      await expect(statusRow(page), "the performers page drew no counts").toBeVisible();

      await statusToggle(page).click();
      await expect(badges(page), "a badge outlived the control").toHaveCount(0);
      await expect(statusRow(page), "the counts outlived the badges").toHaveCount(0);
    });
  });

  test("with no answer from Whisparr, one press sends one request and the row and the control say why no card has a status", async ({
    page,
    baseUrl,
    api,
  }) => {
    await connectNothing(api);
    await seedCoveStudio(api, {
      name: "Linked studio",
      remoteIds: [{ endpoint: STASHDB_ENDPOINT, remoteId: randomUUID() }],
    });
    await seedCoveStudio(api, { name: "Studio with no identifier" });

    const asked = watchAsked(page, STUDIO_STATUS_ROUTE);
    await openList(page, baseUrl, "/studios", entityCards(page));
    await expect(entityCards(page)).toHaveCount(2);

    // A class present in the host stylesheet can still be reset by a later rule there, so the
    // colour is read off the page. Polled because the control fades between its two colours.
    const colour = () => statusToggle(page).evaluate((el) => getComputedStyle(el).color);
    const off = await colour();
    await showStatus(page, STUDIO_STATUS_ROUTE);
    await expect(statusToggle(page)).toHaveAttribute("aria-pressed", "true");
    await expect
      .poll(colour, { message: "the control has the same colour on as off" })
      .not.toBe(off);

    await expect(statusToggle(page)).toHaveAttribute(
      "aria-label",
      `${HIDE_STATUS}. ${COULD_NOT_BE_READ}`,
    );
    await expect(badges(page), "a card claims a status nothing answered").toHaveCount(0);
    await expect(
      page.getByRole("note").filter({ hasText: COULD_NOT_BE_READ }),
      "the row does not say why no card has a status",
    ).toBeVisible();

    await page.waitForTimeout(REPEAT_WINDOW_MS);
    expect(asked, "the page did not ask about its cards in one request").toHaveLength(1);
    expect(asked[0]).toHaveLength(2);

    // The server answers every card read from a held setup reading that found Whisparr
    // unreachable, so the row reads the setup again before it reads the cards.
    const sent = [];
    page.on("request", (request) => {
      const path = new URL(request.url()).pathname;
      if (path === SETUP_READ_AGAIN_ROUTE || path === STUDIO_STATUS_ROUTE) sent.push(path);
    });
    const reread = page.waitForResponse(
      (response) => new URL(response.url()).pathname === STUDIO_STATUS_ROUTE,
    );
    await page.getByRole("button", { name: TRY_AGAIN, exact: true }).click();
    await reread;

    expect(sent, "the row did not read the setup again before the cards").toEqual([
      SETUP_READ_AGAIN_ROUTE,
      STUDIO_STATUS_ROUTE,
    ]);
    await expect(
      page.getByRole("note").filter({ hasText: COULD_NOT_BE_READ }),
      "the row does not say why no card has a status after reading again",
    ).toBeVisible();
  });

  test("a rendered window of scene cards folds into one request", async ({
    page,
    baseUrl,
    api,
  }) => {
    await connectNothing(api);
    for (let seeded = 0; seeded < SEEDED_CARDS; seeded++) await seedScene(api, "Windowed");

    const asked = watchAsked(page, SCENE_STATUS_ROUTE);

    // With no page size the host renders a window of the list and moves it as the reader scrolls.
    await openList(page, baseUrl, "/videos?perPage=0", videoCards(page));

    // The host gives no signal when a window stops growing, so two equal reads stand for one.
    const settledTitles = async () => {
      let held = [];
      await expect
        .poll(
          async () => {
            const read = await cardTitles(page);
            const settled = read.length === held.length;
            held = read;
            return settled;
          },
          {
            message: "the host kept mounting cards",
            timeout: WINDOW_SETTLE_BUDGET_MS,
            intervals: [250, 250, 500, 1_000],
          },
        )
        .toBe(true);
      return held;
    };

    const firstWindow = await settledTitles();
    await showStatus(page, SCENE_STATUS_ROUTE);
    await page.waitForTimeout(REPEAT_WINDOW_MS);
    expect(asked, "one window of cards did not fold into one request").toHaveLength(1);
    expect(asked[0], "the request did not carry every card in the window").toHaveLength(
      firstWindow.length,
    );

    const seen = new Set(firstWindow);
    for (let step = 0; step < SCROLL_STEPS; step++) {
      const before = seen.size;
      await videoCards(page).last().scrollIntoViewIfNeeded();
      for (const title of await settledTitles()) seen.add(title);
      if (seen.size === before) break;
    }
    expect(seen.size, "scrolling mounted no new card").toBeGreaterThan(firstWindow.length);

    await expect
      .poll(() => new Set(asked.flat()).size, { message: "a card was never asked about" })
      .toBeGreaterThanOrEqual(seen.size);
    expect(
      asked.filter((ids) => ids.length < 2),
      "a request carried a single card",
    ).toEqual([]);
  });
});
