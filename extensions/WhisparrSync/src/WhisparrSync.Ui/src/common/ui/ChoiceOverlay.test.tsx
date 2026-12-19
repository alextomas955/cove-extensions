// @vitest-environment jsdom
import { afterEach, expect, onTestFinished, test, vi } from "vitest";
import { cleanup, render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { ChoiceOverlay, type ChoiceRow } from "./ChoiceOverlay";
import { SETUP_INCOMPLETE_REFUSED, selectionMenuHeader } from "./copy";

const navigateToUrl = vi.hoisted(() => vi.fn((_url: string) => true));
vi.mock("@cove/runtime/components", () => ({ navigateToUrl }));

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

test.each([
  [true, [null]],
  [false, []],
])(
  "following the settings link in the refusal closes the panel when the page changed: %s",
  async (pageChanged, expected) => {
    const user = userEvent.setup();
    navigateToUrl.mockReturnValueOnce(pageChanged);
    const answers: (ChoiceRow | null)[] = [];
    render(
      <ChoiceOverlay<ChoiceRow>
        header={selectionMenuHeader(1)}
        reason={SETUP_INCOMPLETE_REFUSED}
        rows={[]}
        cancelLabel="Cancel"
        closeLabel="Close"
        onChoose={(row) => answers.push(row)}
      />,
    );

    await user.click(screen.getByRole("link", { name: "Settings → Extensions → Whisparr Sync" }));

    expect(navigateToUrl).toHaveBeenLastCalledWith("/settings/whisparr-sync");
    expect(answers).toEqual(expected);
  },
);

// jsdom lays nothing out, so the rows' height is stated. The viewport is jsdom's 1024 by 768.
test.each([
  { at: "the top", anchor: new DOMRect(400, 40, 160, 32), placed: { top: "76px", bottom: "" } },
  { at: "the bottom", anchor: new DOMRect(400, 700, 160, 32), placed: { top: "", bottom: "72px" } },
])("opens beside a control near $at of the window, on the side with room", ({ anchor, placed }) => {
  const height = vi.spyOn(HTMLElement.prototype, "scrollHeight", "get").mockReturnValue(240);
  onTestFinished(() => {
    height.mockRestore();
  });
  render(
    <ChoiceOverlay<ChoiceRow>
      header={selectionMenuHeader(1)}
      reason={null}
      rows={ROWS}
      cancelLabel="Cancel"
      closeLabel="Close"
      onChoose={() => undefined}
      anchor={anchor}
    />,
  );

  const { style } = screen.getByRole("menu");
  expect({ top: style.top, bottom: style.bottom }).toEqual(placed);
});
