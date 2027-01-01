// @vitest-environment jsdom
// Each row's input is stamped before a step and looked up after it, because nothing else tells a
// kept DOM node from a new one.
import { test, expect, afterEach } from "vitest";
import { useState } from "react";
import { render, screen, cleanup } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { TextInput } from "@cove-extensions/ui-shared";

import { ObjectArrayEditor } from "./collectionEditors";

interface Row {
  text: string;
  on: boolean;
}

afterEach(cleanup);

function Host(props: Readonly<{ initial: string[] }>) {
  const [rows, setRows] = useState<Row[]>(props.initial.map((text) => ({ text, on: true })));
  return (
    <div>
      <button
        type="button"
        onClick={() => setRows(["W", "X", "Y", "Z"].map((text) => ({ text, on: true })))}
      >
        Replace from outside
      </button>
      <button type="button" onClick={() => setRows(rows.map(({ text, on }) => ({ on, text })))}>
        Save
      </button>
      <ObjectArrayEditor<Row>
        rows={rows}
        onChange={setRows}
        makeRow={() => ({ text: "", on: true })}
        renderRow={(row, i, update) => (
          <TextInput
            value={row.text}
            ariaLabel={`Row ${String(i + 1)}`}
            onChange={(v) => update({ text: v })}
          />
        )}
        addLabel="Add row"
        ordered
      />
    </div>
  );
}

const rowInputs = () => screen.queryAllByRole<HTMLInputElement>("textbox");
const rowValues = () => rowInputs().map((el) => el.value);

function stampRows() {
  rowInputs().forEach((el, i) => {
    el.dataset.stamp = `s${String(i)}`;
  });
}

// A row that was rebuilt has no stamp.
const stamps = () => rowInputs().map((el) => el.dataset.stamp ?? "");

function renderRows(initial: string[]) {
  const user = userEvent.setup();
  render(<Host initial={initial} />);
  expect(rowValues()).toEqual(initial);
  return {
    user,
    press: (label: string) => user.click(screen.getByRole("button", { name: label })),
  };
}

test("removing a row carries the rows below it, with their nodes, up one place", async () => {
  const view = renderRows(["A", "B", "C"]);
  stampRows();

  await view.press("Remove row 1");

  expect(rowValues()).toEqual(["B", "C"]);
  expect(stamps()).toEqual(["s1", "s2"]);
});

test("moving a row down carries its node with it, so a second press moves the same row", async () => {
  const view = renderRows(["A", "B", "C"]);
  stampRows();

  await view.press("Move row 1 down");

  expect(rowValues()).toEqual(["B", "A", "C"]);
  // The button under the user's pointer has to stay A's, or a second press would move B back.
  expect(stamps()).toEqual(["s1", "s0", "s2"]);

  await view.press("Move row 2 down");

  expect(rowValues()).toEqual(["B", "C", "A"]);
});

test("a list replaced from outside rebuilds every row, so no node lands on another row's place", async () => {
  const view = renderRows(["A", "B", "C", "D", "E"]);

  // Two removes put the row keys out of step with the row positions.
  await view.press("Remove row 1");
  await view.press("Remove row 1");
  expect(rowValues()).toEqual(["C", "D", "E"]);

  stampRows();

  await view.press("Replace from outside");

  expect(rowValues()).toEqual(["W", "X", "Y", "Z"]);
  // A stamp here would be an old node given to a new row, with its caret and selection.
  expect(stamps()).toEqual(["", "", "", ""]);
});

test("a save that returns the same rows as new objects keeps every node", async () => {
  const view = renderRows(["A", "B"]);
  stampRows();

  await view.press("Save");

  expect(rowValues()).toEqual(["A", "B"]);
  expect(stamps()).toEqual(["s0", "s1"]);
});
