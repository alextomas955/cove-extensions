// @vitest-environment jsdom
import { test, expect, afterEach } from "vitest";
import { createElement } from "react";
import { render, screen, cleanup } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { AdvancedSection } from "./AdvancedSection";
import { someOptions } from "./testOptions";

const DROP_ORDER_PLACEHOLDER = "Type to add a token";
const ARTICLES_PLACEHOLDER = "Add article, press Enter";
const DROP_ORDER_EXPLANATION = "When the name is too long, these fields are dropped in this order.";

const SHIPS = [
  "Leave it empty to remove them.",
  "{n} is added only when a name already exists.",
  "lowercase",
  "Removed once, from the start of the title.",
  "Only when the name appears as a whole word.",
];

afterEach(cleanup);

async function renderAdvanced() {
  const user = userEvent.setup();
  render(
    createElement(AdvancedSection, {
      // The replace helper shows only for a replacement that is not empty.
      options: { ...someOptions(), illegalReplacement: "_" },
      set: () => undefined,
    }),
  );

  const collapsed = () => screen.queryAllByRole("button", { expanded: false });
  for (const header of collapsed()) await user.click(header);
  expect(collapsed(), "a panel stayed shut").toEqual([]);
}

function counts(sentences: readonly string[]): Record<string, number> {
  return Object.fromEntries(sentences.map((s) => [s, screen.queryAllByText(s).length]));
}

function expected(sentences: readonly string[], n: number): Record<string, number> {
  return Object.fromEntries(sentences.map((s) => [s, n]));
}

test("each shipped line of helper and option copy is on screen exactly once", async () => {
  await renderAdvanced();

  expect(counts(SHIPS)).toEqual(expected(SHIPS, 1));
});

test("the panels stand from what is skipped to how fast the files move", async () => {
  await renderAdvanced();

  const panels = screen.getAllByRole("button", { expanded: true });
  expect(panels.map((panel) => panel.firstElementChild?.firstElementChild?.textContent)).toEqual([
    "Excludes",
    "Clean up the name",
    "Change token values",
    "Length and duplicate names",
    "Files at once",
  ]);
});

test("the drop-order explanation precedes the control it explains", async () => {
  await renderAdvanced();

  const explanation = screen.getByText(DROP_ORDER_EXPLANATION);
  const control = screen.getByPlaceholderText(DROP_ORDER_PLACEHOLDER);
  const precedes = Boolean(
    explanation.compareDocumentPosition(control) & Node.DOCUMENT_POSITION_FOLLOWING,
  );

  expect(precedes).toBe(true);
});

test("the chip controls are named by their own heading, not by a placeholder", async () => {
  await renderAdvanced();

  // By accessible name and by placeholder, so that a name on the wrong control also fails.
  expect(screen.getByRole("combobox", { name: "Drop order" })).toBe(
    screen.getByPlaceholderText(DROP_ORDER_PLACEHOLDER),
  );
  expect(screen.getByRole("textbox", { name: "Articles" })).toBe(
    screen.getByPlaceholderText(ARTICLES_PLACEHOLDER),
  );
});

test("each exclude control is named once", async () => {
  await renderAdvanced();

  for (const label of ["Exclude by tag", "Exclude by studio", "Exclude by source path"]) {
    expect(screen.queryAllByText(label), label).toHaveLength(1);
  }
});

test("a field's helper describes its control rather than joining its name", async () => {
  await renderAdvanced();

  // A helper inside the label would be read as part of the name, and then the exact name fails.
  const control = screen.getByRole("spinbutton", { name: "Copies between drives" });

  const describedBy = control.getAttribute("aria-describedby");
  expect(describedBy, "the helper reaches the control as nothing at all").not.toBeNull();
  expect(document.getElementById(describedBy ?? "")?.textContent).toBe(
    "Keep 1 unless both drives are SSDs, then try 4 to 8.",
  );
});

test("a block of several controls is a group with its heading as the name", async () => {
  await renderAdvanced();

  for (const name of ["Drop order", "Exclude by source path", "Per-token replacements"]) {
    expect(screen.queryAllByRole("group", { name }), name).toHaveLength(1);
  }
  expect(
    screen.queryAllByRole("group", { name: "Drop order", description: DROP_ORDER_EXPLANATION }),
  ).toHaveLength(1);
});
