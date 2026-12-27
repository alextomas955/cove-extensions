// @vitest-environment jsdom
import { test, expect, afterEach } from "vitest";
import { createElement } from "react";
import { render, screen, cleanup } from "@testing-library/react";

import { TokenLegend } from "./TokenLegend";

// Written out, so that the module is not compared with itself.
const IN_USE = /Already in your template\./;

afterEach(cleanup);

function marked(filenameTemplate: string, folderTemplate: string): string[] {
  render(
    createElement(TokenLegend, { onInsert: () => undefined, filenameTemplate, folderTemplate }),
  );

  const chips = screen.getAllByRole("button");
  // A chip inserts its token either way, so it has no pressed state.
  expect(chips.filter((c) => c.hasAttribute("aria-pressed"))).toEqual([]);

  const tinted = chips.filter((c) => c.classList.contains("bg-accent/15"));
  expect(
    screen.queryAllByRole("button", { description: IN_USE }),
    "the tint and the description name different chips",
  ).toEqual(tinted);

  return tinted.map((c) => c.textContent.replace("{ }", "").trim());
}

test("a token in either template is marked, and nothing else is", () => {
  expect(marked("$title{ [$resolution]}", "$studio/$year")).toEqual([
    "$title",
    "$studio",
    "$year",
    "$resolution",
  ]);
});

test("a template using no token leaves every chip unmarked", () => {
  expect(marked("fixed name", "")).toEqual([]);
});
