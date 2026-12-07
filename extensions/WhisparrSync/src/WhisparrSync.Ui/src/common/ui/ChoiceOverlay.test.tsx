// @vitest-environment jsdom
import { afterEach, expect, test } from "vitest";
import { cleanup, render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { ChoiceOverlay, type ChoiceRow } from "./ChoiceOverlay";
import { selectionMenuHeader } from "./copy";

afterEach(cleanup);

const GLYPH: ChoiceRow["icon"] = ({ className }) => <svg className={className} data-glyph="row" />;

const ROWS: ChoiceRow[] = [
  { key: "first", label: "First", icon: GLYPH },
  { key: "second", label: "Second", icon: GLYPH },
];

function draw(rows: readonly ChoiceRow[], chosen: (row: ChoiceRow | null) => void, count = 1) {
  render(
    <ChoiceOverlay<ChoiceRow>
      header={selectionMenuHeader(count)}
      reason={rows.length === 0 ? "Nothing was sent." : null}
      rows={rows}
      cancelLabel="Cancel"
      closeLabel="Close"
      onChoose={chosen}
    />,
  );
}

function items(): HTMLElement[] {
  return screen.getAllByRole("menuitem");
}

test("draws a glyph and a name per row, and nothing else inside one", () => {
  draw(ROWS, () => undefined);

  expect(items().map((item) => item.textContent)).toEqual(["First", "Second", "Cancel"]);
  expect(
    items().every((item) => item.querySelectorAll("svg").length === 1),
    "every row carries exactly one glyph",
  ).toBe(true);
  expect(within(screen.getByRole("menu")).queryAllByRole("paragraph")).toHaveLength(0);
});

test.each([12, 1])(
  "heads the panel with the mark, the product's name and the count at %i",
  (selected) => {
    draw(ROWS, () => undefined, selected);

    const panel = screen.getByRole("menu", { name: `Whisparr · ${String(selected)} selected` });
    expect(within(panel).getByText(selectionMenuHeader(selected))).toBeDefined();
  },
);

test("states the refusal when it is given no rows, and its way out reads Close", () => {
  draw([], () => undefined);

  expect(items().map((item) => item.textContent)).toEqual(["Close"]);
  expect(screen.getByText("Nothing was sent.")).toBeDefined();
});

test("answers the chosen row", async () => {
  const user = userEvent.setup();
  const answers: (ChoiceRow | null)[] = [];
  draw(ROWS, (row) => answers.push(row));

  await user.click(screen.getByRole("menuitem", { name: "Second" }));

  expect(answers).toEqual([ROWS[1]]);
});

test("answers the absent value on the way out and on Escape", async () => {
  const user = userEvent.setup();
  const answers: (ChoiceRow | null)[] = [];
  draw(ROWS, (row) => answers.push(row));

  await user.click(screen.getByRole("menuitem", { name: "Cancel" }));
  await user.keyboard("{Escape}");

  expect(answers).toEqual([null, null]);
});

test("every row the arrow keys must reach carries a menu role, the way out included", () => {
  draw(ROWS, () => undefined);

  expect(items()).toHaveLength(3);
});
