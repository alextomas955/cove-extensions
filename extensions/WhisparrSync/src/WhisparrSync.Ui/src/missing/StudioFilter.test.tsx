// @vitest-environment jsdom
import { afterEach, beforeAll, expect, test, vi } from "vitest";
import { screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { missingPage, YEAR } from "../common/lib/testAnswers";
import { CARD, lastRead, tabOver } from "./testMissingTab";

vi.mock("@cove/runtime/components", () => import("./testCoveList"));

// jsdom has no layout and leaves this method out.
beforeAll(() => {
  Element.prototype.scrollIntoView = () => undefined;
});

afterEach(() => window.history.replaceState({}, "", "/"));

const STUDIOS = {
  key: "studio",
  label: "Studio",
  values: [
    { value: "s-1", label: "Alder Street Films" },
    { value: "s-2", label: "North Quay Pictures" },
    { value: "s-3", label: "Northfield Shorts" },
    { value: "s-4", label: "Northwind Films" },
  ],
};

async function openOver(facets = [STUDIOS, YEAR], address?: string) {
  const user = userEvent.setup();
  tabOver(missingPage({ cards: [CARD], catalogueSize: 1, facets }), address);
  const search = await screen.findByRole("combobox", { name: "Studio" });
  return { user, search };
}

function studioList() {
  return within(screen.getByRole("listbox", { name: "Studios" }));
}

function offered() {
  return studioList()
    .queryAllByRole("option")
    .map((option) => option.textContent);
}

function chosen() {
  return studioList().queryByRole("option", { selected: true })?.textContent ?? null;
}

function highlighted(search: HTMLElement) {
  const id = search.getAttribute("aria-activedescendant");
  return id === null ? null : document.getElementById(id)?.textContent;
}

test("lists every studio with their number, and chooses none by itself", async () => {
  const { search } = await openOver();

  expect(offered()).toEqual([
    "Alder Street Films",
    "North Quay Pictures",
    "Northfield Shorts",
    "Northwind Films",
  ]);
  expect(screen.getByText("4 studios")).toBeTruthy();
  expect(chosen()).toBeNull();
  expect(highlighted(search)).toBeNull();
});

test("letters in any case narrow the list, and Enter takes the highlighted studio", async () => {
  const { user, search } = await openOver();

  await user.type(search, " NORTH");
  expect(offered()).toEqual(["North Quay Pictures", "Northfield Shorts", "Northwind Films"]);
  expect(screen.getByText("3 of 4 studios")).toBeTruthy();
  expect(highlighted(search)).toBe("North Quay Pictures");

  await user.keyboard("{ArrowDown}{ArrowDown}{ArrowDown}{ArrowUp}");
  expect(highlighted(search)).toBe("Northfield Shorts");
  await user.keyboard("{Enter}");

  expect(chosen()).toBe("Northfield Shorts");
  expect(offered()).toHaveLength(4);
  expect(lastRead()).not.toContain("filters");

  await user.click(screen.getByRole("button", { name: "Apply" }));
  expect(await screen.findByText("Studio: = Northfield Shorts")).toBeTruthy();
  expect(new URLSearchParams(lastRead()).get("filters")).toBe("studio:s-3");
});

test("says that no studio has the typed letters in its name, and Enter then takes none", async () => {
  const { user, search } = await openOver();

  await user.type(search, "norhtwind{Enter}");

  expect(offered()).toEqual([]);
  expect(screen.getByText("0 of 4 studios")).toBeTruthy();
  expect(screen.getByText("No studio in this list has “norhtwind” in its name.")).toBeTruthy();

  await user.clear(search);
  expect(chosen()).toBeNull();
});

test("a press on another studio takes the place of the chosen one", async () => {
  const { user } = await openOver(undefined, "/studios/7?wsmFilters=studio%3As-4");
  expect(await screen.findByText("Studio: = Northwind Films")).toBeTruthy();
  expect(chosen()).toBe("Northwind Films");

  await user.click(screen.getByRole("option", { name: "Alder Street Films" }));

  expect(chosen()).toBe("Alder Street Films");
});

test("a name is found with or without its accents", async () => {
  const { user, search } = await openOver([
    {
      ...STUDIOS,
      values: [
        { value: "s-1", label: "Café Films" },
        { value: "s-2", label: "Cafe\u0301 Shorts" },
        { value: "s-3", label: "Cafeteria House" },
        { value: "s-4", label: "Northwind Films" },
      ],
    },
  ]);
  const cafes = ["Café Films", "Cafe\u0301 Shorts", "Cafeteria House"];

  await user.type(search, "cafe");
  expect(offered()).toEqual(cafes);
  await user.clear(search);
  await user.type(search, "CAFÉ");
  expect(offered()).toEqual(cafes);
});

// The server gives the studios with one name as one value.
const TWINS = {
  ...STUDIOS,
  values: [
    { value: "s-1", label: "Alder Street Films" },
    { value: "s-2,s-5", label: "Northwind Films" },
  ],
};

test("a name of two studios is chosen once and asks for the scenes of both", async () => {
  const { user } = await openOver([TWINS]);
  expect(screen.getByText("2 studios")).toBeTruthy();

  await user.click(screen.getByRole("option", { name: "Northwind Films" }));
  await user.click(screen.getByRole("button", { name: "Apply" }));

  expect(await screen.findByText("Studio: = Northwind Films")).toBeTruthy();
  expect(chosen()).toBe("Northwind Films");
  expect(new URLSearchParams(lastRead()).get("filters")).toBe("studio:s-2%2Cs-5");
});

test("a link to one of two studios with the same name still shows the name", async () => {
  await openOver([TWINS], "/studios/7?wsmFilters=studio%3As-5");

  expect(await screen.findByText("Studio: = Northwind Films")).toBeTruthy();
  expect(chosen()).toBe("Northwind Films");
  expect(new URLSearchParams(lastRead()).get("filters")).toBe("studio:s-5");
});

test("a list with no Studio facet has no Studio filter", async () => {
  tabOver(missingPage({ cards: [CARD], catalogueSize: 1, facets: [YEAR] }));

  expect(await screen.findByText("1 in all")).toBeTruthy();
  expect(screen.queryByRole("combobox", { name: "Studio" })).toBeNull();
});
