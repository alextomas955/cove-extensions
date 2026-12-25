// What the Missing tab takes from the Cove page around it: the address, the list shortcuts, the
// range selection, the pager and the stylesheet that paints focus and links. Each page of scenes is
// answered here, so no Whisparr is started.
import { randomUUID } from "node:crypto";

import { SETTINGS_PATH } from "../../../src/WhisparrSync.Ui/src/common/ui/copy.ts";
import { extensionRoute, STASHDB_ENDPOINT } from "../../lib/contract.mjs";
import { missingCard, missingCards, missingPage, missingTab, visit } from "../../lib/steps.mjs";
import { expect, seedCoveStudio, seedCoveVideo, test } from "../../lib/whisparr-sync-fixtures.mjs";

const SEARCH = "sunrise";
const SORT = "title";
const PERFORMER = { value: "first", label: "A performer" };
// The tab is opened at this page size, so two pages need only a few scenes.
const SCENES_ON_A_PAGE = 4;

/**
 * Answers the tab's own reads with two pages of scenes under a setup that passes.
 *
 * @returns {Promise<object>} the studio the tab is open on
 */
async function openTheTab(page, baseUrl, api, { unmatchedVideos = null } = {}) {
  const studio = await seedCoveStudio(api, { name: `Studio ${randomUUID().slice(0, 8)}` });
  const scenes = Array.from({ length: SCENES_ON_A_PAGE * 2 }, (_, index) =>
    missingCard({ title: `Scene ${String(index)}`, sceneUrl: "https://source.invalid/scene" }),
  );

  await page.route(`**${extensionRoute("setup")}`, (route) =>
    route.fulfill({ json: { ready: true, checkedAtUtc: "2026-01-01T00:00:00Z", items: [] } }),
  );
  await page.route(/\/missing\?/, (route) => {
    const asked = Number(new URL(route.request().url()).searchParams.get("page"));
    const from = (asked - 1) * SCENES_ON_A_PAGE;
    return route.fulfill({
      json: missingPage({
        cards: scenes.slice(from, from + SCENES_ON_A_PAGE),
        catalogueSize: scenes.length,
        page: asked,
        perPage: SCENES_ON_A_PAGE,
        lastPage: 2,
        rangeFrom: from + 1,
        rangeTo: from + SCENES_ON_A_PAGE,
        facets: [
          { key: "performer", label: "Performer", values: [PERFORMER], reportedValueCount: 1 },
        ],
        unmatchedVideos,
      }),
    });
  });

  await visit(
    page,
    baseUrl,
    `/studio/${String(studio.id)}?wsmPerPage=${String(SCENES_ON_A_PAGE)}`,
    missingTab(page),
    "the studio detail page",
  );
  await missingTab(page).click();
  await expect(missingCards(page)).toHaveCount(SCENES_ON_A_PAGE);
  return studio;
}

const searchField = (page) => page.getByLabel("Search list", { exact: true });
const sortControl = (page) => page.getByLabel("Primary sort", { exact: true });
const performerInForce = (page) =>
  page.getByRole("button", { name: "Remove filter: Performer", exact: true });

async function filterByPerformer(page) {
  await page.getByRole("button", { name: "Filters", exact: true }).click();
  const dialog = page.getByRole("dialog");
  await dialog.getByRole("tab", { name: "Performer", exact: true }).click();
  await dialog.getByRole("combobox").selectOption(PERFORMER.value);
  await dialog.getByRole("button", { name: "Apply", exact: true }).click();
}

async function expectTheNarrowedView(page) {
  await expect(searchField(page)).toHaveValue(SEARCH);
  await expect(sortControl(page)).toHaveValue(SORT);
  await expect(performerInForce(page)).toBeVisible();
}

test("the search, the ordering and the filter survive a reload and a change of tab", async ({
  page,
  baseUrl,
  api,
}) => {
  await openTheTab(page, baseUrl, api);

  await searchField(page).fill(SEARCH);
  await expect(page).toHaveURL((url) => url.searchParams.get("wsmQ") === SEARCH);
  await sortControl(page).selectOption(SORT);
  await filterByPerformer(page);
  await expect(page).toHaveURL((url) => url.searchParams.has("wsmFilters"));

  await page.reload();
  await missingTab(page).click();
  await expectTheNarrowedView(page);

  // Cove deletes the list keys of its own from the address on every tab change.
  await page.getByRole("tab").first().click();
  await expect(missingCards(page)).toHaveCount(0);
  await missingTab(page).click();
  await expectTheNarrowedView(page);
});

test("Cove's list shortcuts, its range selection and its pager act on the tab's scenes, and every control shows focus", async ({
  page,
  baseUrl,
  api,
}) => {
  await openTheTab(page, baseUrl, api);
  const cards = missingCards(page);
  const selected = (count) => page.getByText(`${String(count)} selected`, { exact: true });
  const anySelected = page.getByText(/^\d+ selected$/);
  const tick = (index, options) =>
    cards.nth(index).getByRole("button", { name: "Select scene" }).click(options);

  await page.keyboard.press("s");
  await page.keyboard.press("a");
  await expect(selected(SCENES_ON_A_PAGE)).toBeVisible();
  await page.keyboard.press("s");
  await page.keyboard.press("n");
  await expect(anySelected).toHaveCount(0);

  await tick(1);
  await tick(3, { modifiers: ["Shift"] });
  await expect(selected(3)).toBeVisible();

  await page.keyboard.press("s");
  await page.keyboard.press("i");
  await expect(selected(1)).toBeVisible();

  // The ring and the accent border are classes the host stylesheet has to declare.
  const button = (name) => page.getByRole("button", { name, exact: true });
  const card = cards.first();
  const controls = [
    button("Refresh"),
    button("Monitor"),
    card.getByRole("link").first(),
    card.getByRole("button", { name: "Deselect scene" }),
    card.getByRole("button", { name: /^Monitor / }),
  ];
  for (const control of controls) {
    const drawn = () =>
      control.evaluate((element) => {
        const { boxShadow, borderColor, outlineStyle } = window.getComputedStyle(element);
        return [boxShadow, borderColor, outlineStyle].join("|");
      });
    const unfocused = await drawn();
    await control.focus();
    await expect
      .poll(drawn, { message: `${String(control)} looks the same with and without focus` })
      .not.toBe(unfocused);
  }

  await page.getByRole("button", { name: "Next page" }).first().click();
  await expect(cards.filter({ hasText: "Scene 4" })).toBeVisible();
  await expect(anySelected).toHaveCount(0);
});

// The filter is one of Cove's own, read from the address. Cove shows every video for an address it
// cannot read. The second matched video stores another spelling of the source's address.
test("the videos that cannot be matched open on the studio's Videos tab, without the matched ones", async ({
  page,
  baseUrl,
  api,
}) => {
  const studio = await openTheTab(page, baseUrl, api, {
    unmatchedVideos: { count: 1, total: 3, sourceDomain: new URL(STASHDB_ENDPOINT).hostname },
  });
  for (const endpoint of [STASHDB_ENDPOINT, `${STASHDB_ENDPOINT}/`]) {
    await seedCoveVideo(api, {
      title: "Matched video",
      studioId: studio.id,
      remoteIds: [{ endpoint, remoteId: randomUUID() }],
    });
  }
  await seedCoveVideo(api, { title: "Unmatched video", studioId: studio.id });

  await page.getByRole("link", { name: "Show this video", exact: true }).click();

  await expect(page.getByText("Unmatched video", { exact: true }).first()).toBeVisible();
  await expect(page.getByText("Matched video", { exact: true })).toHaveCount(0);
  await expect(missingTab(page)).toHaveAttribute("aria-selected", "false");
});

// The underline is a class the host stylesheet has to declare. With no Whisparr connected the tab
// states where to connect one, and names that place as a link.
test("a place named inside a sentence is underlined, so it is not told from the text by colour alone", async ({
  page,
  baseUrl,
  api,
}) => {
  const studio = await seedCoveStudio(api, { name: `Studio ${randomUUID().slice(0, 8)}` });
  await visit(
    page,
    baseUrl,
    `/studio/${String(studio.id)}`,
    missingTab(page),
    "the studio detail page",
  );
  await missingTab(page).click();

  const place = page.getByRole("link", { name: SETTINGS_PATH, exact: true }).first();
  await expect(place).toHaveCSS("text-decoration-line", "underline");
});
