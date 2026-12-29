import { test } from "vitest";
import assert from "node:assert/strict";

import { nextActiveIndex, suggestionOptions, availableOptions } from "./chipOptions";

const TOKENS = ["title", "studio", "parentStudio", "studioCode", "date", "year"];

test("with nothing picked and a blank query, every suggestion is offered in the set's order", () => {
  assert.deepEqual(suggestionOptions(TOKENS, [], ""), TOKENS);
  assert.deepEqual(suggestionOptions(TOKENS, [], "   "), TOKENS);
});

test("a suggestion already picked is not offered again", () =>
  assert.deepEqual(suggestionOptions(TOKENS, ["studio", "year"], ""), [
    "title",
    "parentStudio",
    "studioCode",
    "date",
  ]));

test("a folding key treats a pick in another case as the same pick", () => {
  const fold = (value: string) => value.toLowerCase();
  assert.deepEqual(suggestionOptions(TOKENS, ["STUDIO", "Year"], "", fold), [
    "title",
    "parentStudio",
    "studioCode",
    "date",
  ]);
  // The original spelling, never the folded one.
  assert.deepEqual(suggestionOptions(["Title", "Studio"], [], "", fold), ["Title", "Studio"]);
});

test("without a key a pick in another case is a different pick", () =>
  assert.deepEqual(suggestionOptions(TOKENS, ["STUDIO"], "studio"), [
    "studio",
    "parentStudio",
    "studioCode",
  ]));

test("the query is trimmed, filters case-insensitively and keeps the suggestion set's order", () => {
  assert.deepEqual(suggestionOptions(TOKENS, [], "stud"), ["studio", "parentStudio", "studioCode"]);
  assert.deepEqual(suggestionOptions(TOKENS, [], "STUD"), ["studio", "parentStudio", "studioCode"]);
  assert.deepEqual(suggestionOptions(TOKENS, [], "  year  "), ["year"]);
});

test("a query matching nothing offers nothing, so the caller can hide the list", () =>
  assert.deepEqual(suggestionOptions(TOKENS, [], "zzz"), []));

test.each([
  ["an empty list has no active index going forward", -1, 0, 1, -1],
  ["an empty list has no active index going back", -1, 0, -1, -1],
  ["an empty list has none from an index it never held", 2, 0, 1, -1],
  ["from no selection, forward takes the first option", -1, 4, 1, 0],
  ["from no selection, back takes the last option", -1, 4, -1, 3],
  ["the active index wraps forward off the end", 3, 4, 1, 0],
  ["the active index wraps back off the start", 0, 4, -1, 3],
  ["an index past the end of a shrunken list counts as no selection going forward", 9, 4, 1, 0],
  ["an index past the end of a shrunken list counts as no selection going back", 9, 4, -1, 3],
] as const)("%s", (_name, active, count, step, next) =>
  assert.equal(nextActiveIndex(active, count, step), next),
);

test("availableOptions offers only not-yet-picked options, in the canonical order", () => {
  const opts = [
    { value: "Male", label: "Male" },
    { value: "Female", label: "Female" },
    { value: "Intersex", label: "Intersex" },
  ];
  assert.deepEqual(
    availableOptions(opts, ["Female"]).map((o) => o.value),
    ["Male", "Intersex"],
  );
  assert.deepEqual(availableOptions(opts, []), opts);
  assert.deepEqual(availableOptions(opts, ["Male", "Female", "Intersex"]), []);
});
