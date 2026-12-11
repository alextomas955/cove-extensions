// @vitest-environment jsdom
// The bar's two verbs are the same verbs the entity menu and the batch overlay offer, so they draw
// the shared table's marks.
import { afterEach, expect, test, vi } from "vitest";
import { useState } from "react";
import { act, cleanup, render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { SELECTION_MONITOR, SELECTION_UNMONITOR } from "../common/ui/copy";
import { VERB_GLYPH } from "../common/ui/verbGlyphs";
import { MissingSelectionBar } from "./MissingSelectionBar";
import type { SelectionOutcome } from "./missingSelectionLogic";

afterEach(cleanup);

vi.mock("@cove/runtime/components", () => ({ useKeySequence: () => undefined }));

/** The `lucide-<name>` class the drawn svg carries. */
function markIn(element: Element): string {
  const classes = element.querySelector("svg")?.getAttribute("class") ?? "";
  return classes.split(" ").find((one) => one.startsWith("lucide-")) ?? "no mark";
}

function barWithOneTicked(setupReason: string | null = null, onMonitor = () => undefined) {
  render(
    <MissingSelectionBar
      loadedPageIds={["s-1"]}
      selected={new Set(["s-1"])}
      outcome={{ kind: "atRest" }}
      runUnderWay={false}
      onSelect={() => undefined}
      onMonitorSelection={onMonitor}
      onUnmonitorSelection={() => undefined}
      setupReason={setupReason}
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

// A press disables the verb it was made on, the browser blurs a control it disables, and a refused
// run leaves the reader with nowhere to press again from.
test("focus returns to the verb a refused run was pressed from", async () => {
  const user = userEvent.setup();
  let settle: (() => void) | undefined;

  function Harness() {
    const [outcome, setOutcome] = useState<SelectionOutcome>({ kind: "atRest" });
    settle = () => {
      setOutcome({ kind: "refused", refusal: "notStarted" });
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
        setupReason={null}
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

test("both verbs are unavailable while a setup check fails, and name that reason", async () => {
  const user = userEvent.setup();
  const reason =
    "Whisparr Sync is not set up. This check failed: Import webhook. The Whisparr Sync settings say what to change.";
  let pressed = 0;
  barWithOneTicked(reason, () => {
    pressed++;
  });

  for (const verb of [SELECTION_MONITOR, SELECTION_UNMONITOR]) {
    const control = screen.getByRole<HTMLButtonElement>("button", { name: `${verb} ${reason}` });
    expect(control.disabled, verb).toBe(true);
    expect(control.title, verb).toBe(reason);
  }
  await user.click(screen.getByRole("button", { name: `${SELECTION_MONITOR} ${reason}` }));
  expect(pressed).toBe(0);
});
