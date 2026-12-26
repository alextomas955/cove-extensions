// @vitest-environment jsdom
import { afterEach, beforeEach, expect, test, vi } from "vitest";
import { cleanup, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { errorAnswer, neverAnswers, onRoute, resetHost } from "../common/lib/testHost";
import { missingPage } from "../common/lib/testAnswers";
import type { Sent } from "../common/lib/testRoutes";
import { type MissingPageView } from "../wire";
import * as copy from "./missingCopy";
import {
  canStillGrow,
  CARD,
  lastRead,
  MISSING,
  NEIGHBOUR,
  tabFilteredTo2024,
  tabOver,
  WHOLE_LIST,
} from "./testMissingTab";

vi.mock("@cove/runtime/api", () => import("../common/lib/testHost"));
vi.mock("@cove/runtime/components", () => import("./testCoveList"));

beforeEach(() => {
  resetHost();
});

afterEach(() => {
  cleanup();
  vi.useRealTimers();
  window.history.replaceState({}, "", "/");
});

test("states both figures while Whisparr lists fewer than the source counts", async () => {
  tabOver(
    missingPage({
      instanceCatalogueCount: 340,
      providerCatalogueCount: 1205,
      cards: [CARD],
      catalogueSize: 12,
    }),
  );

  expect(await screen.findByText(canStillGrow("340", "1,205"))).toBeDefined();
});

test("says older scenes can be absent above the cards of a studio monitored for new releases", async () => {
  tabOver(
    missingPage({
      cards: [CARD],
      catalogueSize: 1,
      instanceCatalogueCount: 3,
      providerCatalogueCount: 3806,
    }),
    "futureScenes",
  );

  expect(
    await screen.findByText(
      "Whisparr monitors only new releases for this studio. Older scenes can be absent from this list.",
    ),
  ).toBeDefined();
});

test("no count is stated before the first read answers", async () => {
  tabOver(missingPage({ cards: [CARD], catalogueSize: 12 }));

  expect(screen.getByText("Loading…")).toBeDefined();
  expect(await screen.findByText("12 in all")).toBeDefined();
});

test.each([
  ["the source did not answer", missingPage({ refusal: "providerUnreachable" })],
  ["Cove's own route failed", errorAnswer(500)],
])("a search whose read failed states no count and can still be changed: %s", async (_, answer) => {
  const user = userEvent.setup();
  tabOver(missingPage(), "allScenes", "/studios/7?wsmQ=sea");
  onRoute("GET", MISSING, (call) =>
    call.query.get("q") === "sea" ? answer : missingPage({ cards: [CARD], catalogueSize: 12 }),
  );

  expect(await screen.findByRole("alert")).toBeDefined();
  expect(screen.queryByText(/in all$/)).toBeNull();

  await user.clear(screen.getByRole("textbox", { name: "Search list" }));
  await user.tab();

  expect(await screen.findByText("12 in all")).toBeDefined();
  expect(screen.queryByRole("alert")).toBeNull();
});

test("while a search is read, its count is not stated and no page of it is asked for", async () => {
  const user = userEvent.setup();
  tabOver(missingPage({ cards: [CARD], catalogueSize: 412 }));
  const answer = Promise.withResolvers<Sent<MissingPageView>>();
  onRoute("GET", MISSING, (call) =>
    call.query.get("q") === "sea"
      ? answer.promise
      : missingPage({ cards: [CARD], catalogueSize: 412 }),
  );
  expect(await screen.findByText("412 in all")).toBeDefined();

  await user.type(screen.getByRole("textbox", { name: "Search list" }), "sea");
  await user.tab();

  expect(await screen.findByText("Loading…")).toBeDefined();
  expect(screen.getByText(CARD.title)).toBeDefined();
  await user.click(screen.getByRole("button", { name: "Next page" }));
  expect(lastRead()).toBe("page=1&perPage=40&q=sea");

  answer.resolve(missingPage({ cards: [CARD], catalogueSize: 3 }));
  expect(await screen.findByText("3 in all")).toBeDefined();
});

test("while the next page is read, the count stays", async () => {
  const user = userEvent.setup();
  tabOver(missingPage({ cards: [CARD], catalogueSize: 412 }));
  await screen.findByText("412 in all");
  onRoute("GET", MISSING, neverAnswers);

  await user.click(screen.getByRole("button", { name: "Next page" }));

  await waitFor(() => {
    expect(lastRead()).toBe("page=2&perPage=40");
  });
  expect(screen.getByText("412 in all")).toBeDefined();
});

test("Monitor all listed waits for the list a cleared filter asks for, then confirms its count", async () => {
  const user = userEvent.setup();
  const answer = Promise.withResolvers<Sent<MissingPageView>>();
  tabFilteredTo2024(() => answer.promise);
  await screen.findByText(CARD.title);

  await user.click(screen.getByRole("button", { name: "Remove filter: Year" }));

  const held = screen.getByRole("button", {
    name: `${copy.MISSING_MONITOR_ALL}. ${copy.MISSING_LIST_IS_BEING_READ}`,
  });
  await user.click(held);
  expect(screen.queryByRole("dialog")).toBeNull();

  answer.resolve(WHOLE_LIST);
  await user.click(await screen.findByRole("button", { name: copy.MISSING_MONITOR_ALL }));
  expect(screen.getByRole("dialog").textContent).toContain(copy.monitorAllConfirmation(2));
});

const FIVE_PAGES = missingPage({ cards: [CARD, NEIGHBOUR], catalogueSize: 200 });

test("the search and the sort read the first page of the list they ask for", async () => {
  const user = userEvent.setup();
  tabOver(FIVE_PAGES, "allScenes", "/studios/7?wsmPage=3");
  await screen.findByText(CARD.title);
  expect(lastRead()).toBe("page=3&perPage=40");

  await user.selectOptions(screen.getByRole("combobox", { name: "Primary sort" }), "Title");
  await waitFor(() => {
    expect(lastRead()).toBe("page=1&perPage=40&sort=title-desc");
  });

  await user.type(screen.getByRole("textbox", { name: "Search list" }), "sea");
  await user.tab();
  await waitFor(() => {
    expect(lastRead()).toBe("page=1&perPage=40&sort=title-desc&q=sea");
  });
});

test("Select shown, Invert and Deselect all act on the cards on the page", async () => {
  const user = userEvent.setup();
  tabOver(FIVE_PAGES);
  await user.click(await screen.findByRole("button", { name: `Select ${CARD.title}` }));
  const press = (name: string) => user.click(screen.getByRole("button", { name }));
  const selected = () =>
    screen
      .queryAllByRole("button", { name: /^Deselect (?!all)/ })
      .map((one) => one.getAttribute("aria-label"));

  await press("Invert");
  expect(selected()).toEqual([`Deselect ${NEIGHBOUR.title}`]);
  await press("Select shown");
  expect(selected()).toEqual([`Deselect ${CARD.title}`, `Deselect ${NEIGHBOUR.title}`]);
  await press("Deselect all");
  expect(selected()).toEqual([]);
});

test("an address past the end of the list opens the last page", async () => {
  tabOver(missingPage(), "allScenes", "/studios/7?wsmPage=7");
  onRoute("GET", MISSING, (call) =>
    call.query.get("page") === "7"
      ? missingPage({ catalogueSize: 6 })
      : missingPage({
          cards: [CARD],
          catalogueSize: 6,
        }),
  );

  expect(await screen.findByText(CARD.title)).toBeDefined();
  // The first page is the address with no page in it.
  expect(new URLSearchParams(window.location.search).get("wsmPage")).toBeNull();
});

test("states nothing where the source answered no figure", async () => {
  tabOver(
    missingPage({
      instanceCatalogueCount: 340,
      providerCatalogueCount: null,
      cards: [CARD],
      catalogueSize: 12,
    }),
  );

  await screen.findByText(CARD.title);
  expect(screen.queryAllByRole("status").filter((one) => one.textContent !== "")).toEqual([]);
});
