import { expect, test } from "vitest";

import { runCovers, runOver, runOverEverything } from "./missingRunLogic";

const WHOLE_LIST = { q: "", filters: {} };

test("a run over a selection covers the scenes it named and no other", () => {
  const run = runOver(["scene-a", "scene-b"]);

  expect(runCovers(run, "scene-a", WHOLE_LIST)).toBe(true);
  expect(runCovers(run, "scene-b", WHOLE_LIST)).toBe(true);
  expect(runCovers(run, "scene-c", WHOLE_LIST)).toBe(false);
});

test.each([
  ["the list it was started over", { q: "", filters: { year: "2024" } }, true],
  ["a narrower list", { q: "harbor", filters: { performer: "p-1", year: "2024" } }, true],
  ["the list with its filter cleared", WHOLE_LIST, false],
  ["the list with another value of its filter", { q: "", filters: { year: "2023" } }, false],
])("a run over a filtered list covers %s: %s", (_named, shown, covered) => {
  const run = runOverEverything({ q: "", filters: { year: "2024" } });

  expect(runCovers(run, "scene-a", shown)).toBe(covered);
});

test("a run over a searched list covers no card once the search is cleared", () => {
  const run = runOverEverything({ q: "harbor", filters: {} });

  expect(runCovers(run, "scene-a", { q: "harbor", filters: {} })).toBe(true);
  expect(runCovers(run, "scene-a", WHOLE_LIST)).toBe(false);
});

test("no run covers nothing", () => {
  expect(runCovers(null, "scene-a", WHOLE_LIST)).toBe(false);
});

// The caller hands over the selection it holds, which it goes on to change.
test("the scenes a run names are held apart from the list it was given", () => {
  const selection = ["scene-a"];
  const run = runOver(selection);
  selection.push("scene-b");

  expect(runCovers(run, "scene-b", WHOLE_LIST)).toBe(false);
});
