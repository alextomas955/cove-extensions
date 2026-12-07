// @vitest-environment jsdom
// The bar's two verbs are the same verbs the entity menu and the batch overlay offer, so they draw
// the shared table's marks.
import { afterEach, expect, test, vi } from "vitest";
import { useState } from "react";
import { act, cleanup, render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { SELECTION_MONITOR, SELECTION_UNMONITOR } from "../common/ui/copy";
import { VERB_GLYPH } from "../common/ui/verbGlyphs";
import type { SelectionOutcome } from "./missingSelectionLogic";

afterEach(cleanup);

vi.mock("@cove-extensions/ui-shared", () => ({ Spinner: () => <span>working</span> }));

vi.mock("@cove/runtime/components", () => ({ useKeySequence: () => undefined }));

const { MissingSelectionBar } = await import("./MissingSelectionBar");

/** The `lucide-<name>` class the drawn svg carries. */
function markIn(element: Element): string {
  const classes = element.querySelector("svg")?.getAttribute("class") ?? "";
  return classes.split(" ").find((one) => one.startsWith("lucide-")) ?? "no mark";
}

function barWithOneTicked() {
  render(
    <MissingSelectionBar
      loadedPageIds={["s-1"]}
      selected={new Set(["s-1"])}
      outcome={{ kind: "atRest" }}
      runUnderWay={false}
      onSelect={() => undefined}
      onMonitorSelection={() => undefined}
      onUnmonitorSelection={() => undefined}
    />,
  );
}

// Rendered through the table rather than compared to a name, so the assertion follows the table
// when a verb's mark is changed there and fails when a surface stops reading it.
function tableMark(verb: "monitor" | "unmonitor"): string {
  const Glyph = VERB_GLYPH[verb];
  const { container } = render(<Glyph />);
  return markIn(container);
}

test("the bar draws the monitor verb's own mark", () => {
  barWithOneTicked();

  expect(markIn(screen.getByRole("button", { name: SELECTION_MONITOR }))).toBe(
    tableMark("monitor"),
  );
});

test("the bar draws the unmonitor verb's own mark", () => {
  barWithOneTicked();

  expect(markIn(screen.getByRole("button", { name: SELECTION_UNMONITOR }))).toBe(
    tableMark("unmonitor"),
  );
});

test("the bar's two verbs are not the same mark", () => {
  barWithOneTicked();

  expect(markIn(screen.getByRole("button", { name: SELECTION_MONITOR }))).not.toBe(
    markIn(screen.getByRole("button", { name: SELECTION_UNMONITOR })),
  );
});

// A press disables the verb it was made on, the browser blurs a control it disables, and a refused
// run leaves the reader with nowhere to press again from.
test("focus returns to the verb a refused run was pressed from", async () => {
  const user = userEvent.setup();
  let settle: (() => void) | undefined;

  function Harness() {
    const [outcome, setOutcome] = useState<SelectionOutcome>({ kind: "atRest" });
    settle = () => {
      setOutcome({ kind: "refused", refusal: "noInstanceConnected" });
    };
    return (
      <MissingSelectionBar
        loadedPageIds={["s-1"]}
        selected={new Set(["s-1"])}
        outcome={outcome}
        runUnderWay={false}
        onSelect={() => undefined}
        onMonitorSelection={() => {
          setOutcome({ kind: "inFlight" });
        }}
        onUnmonitorSelection={() => undefined}
      />
    );
  }

  render(<Harness />);

  await user.click(screen.getByRole("button", { name: SELECTION_MONITOR }));
  // Every browser blurs a control the moment it is disabled, leaving focus on the body. jsdom
  // leaves focus where it is and ignores `blur()` on a disabled element, so the state the bar has
  // to repair is reached by dropping focus off an element that is removed.
  const goes = document.createElement("input");
  document.body.append(goes);
  goes.focus();
  goes.remove();
  expect(document.activeElement, "the press was set up with focus still somewhere").toBe(
    document.body,
  );

  act(() => {
    settle?.();
  });

  expect(document.activeElement).toBe(screen.getByRole("button", { name: SELECTION_MONITOR }));
});
