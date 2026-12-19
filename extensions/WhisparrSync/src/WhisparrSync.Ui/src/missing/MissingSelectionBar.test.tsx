// @vitest-environment jsdom
// The bar's verbs are the same verbs the entity menu and the batch overlay offer, so they draw the
// shared table's marks.
import { afterEach, expect, test, vi } from "vitest";
import { useState } from "react";
import { act, cleanup, render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { SELECTION_MONITOR, SELECTION_SEARCH, SELECTION_UNMONITOR } from "../common/ui/copy";
import { VERB_GLYPH } from "../common/ui/verbGlyphs";
import { MissingSelectionBar } from "./MissingSelectionBar";
import type { SelectionOutcome } from "./missingSelectionLogic";

afterEach(cleanup);

vi.mock("@cove/runtime/components", async (importOriginal) => ({
  ...(await importOriginal<object>()),
  useKeySequence: () => undefined,
}));

/** The `lucide-<name>` class the drawn svg carries. */
function markIn(element: Element): string {
  const classes = element.querySelector("svg")?.getAttribute("class") ?? "";
  return classes.split(" ").find((one) => one.startsWith("lucide-")) ?? "no mark";
}

function barWithOneTicked(
  setupReason: string | null = null,
  onMonitor = () => undefined,
  onSearch = () => undefined,
  selected: ReadonlySet<string> = new Set(["s-1"]),
) {
  render(
    <MissingSelectionBar
      loadedPageIds={["s-1", "s-2", "s-3"]}
      selected={selected}
      outcome={{ kind: "atRest" }}
      line={null}
      runUnderWay={false}
      onSelect={() => undefined}
      onMonitorSelection={onMonitor}
      onUnmonitorSelection={() => undefined}
      onSearchSelection={onSearch}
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
      setOutcome({ kind: "refused", sentence: "Nothing was changed." });
    };
    return (
      <MissingSelectionBar
        loadedPageIds={["s-1"]}
        selected={new Set(["s-1"])}
        outcome={outcome}
        line={null}
        runUnderWay={false}
        onSelect={() => undefined}
        onMonitorSelection={() => {
          setOutcome({ kind: "inFlight" });
        }}
        onUnmonitorSelection={() => undefined}
        onSearchSelection={() => undefined}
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

// Every verb waits on the run, but a spinner on all three reads as three runs.
test("only the verb that was pressed spins while its run is under way", async () => {
  const user = userEvent.setup();

  function Harness() {
    const [outcome, setOutcome] = useState<SelectionOutcome>({ kind: "atRest" });
    return (
      <MissingSelectionBar
        loadedPageIds={["s-1"]}
        selected={new Set(["s-1"])}
        outcome={outcome}
        line={null}
        runUnderWay={false}
        onSelect={() => undefined}
        onMonitorSelection={() => {
          setOutcome({ kind: "inFlight" });
        }}
        onUnmonitorSelection={() => undefined}
        onSearchSelection={() => undefined}
        setupReason={null}
      />
    );
  }

  render(<Harness />);
  const before = markIn(screen.getByRole("button", { name: SELECTION_MONITOR }));
  await user.click(screen.getByRole("button", { name: SELECTION_MONITOR }));

  expect(markIn(screen.getByRole("button", { name: /^Monitor / }))).not.toBe(before);
  expect(markIn(screen.getByRole("button", { name: /^Unmonitor / }))).toBe(tableMark("unmonitor"));
});

test("search states the count and what it costs, and sends only once confirmed", async () => {
  const user = userEvent.setup();
  let searched = 0;
  barWithOneTicked(
    null,
    () => undefined,
    () => {
      searched++;
    },
    new Set(["s-1", "s-2", "s-3"]),
  );

  await user.click(screen.getByRole("button", { name: SELECTION_SEARCH }));

  const dialog = screen.getByRole("dialog", { name: SELECTION_SEARCH });
  expect(dialog.textContent).toContain(
    "This covers 3 scenes. Whisparr searches every indexer for each selected scene it has an entry for and downloads what it finds. That uses indexer traffic and disk.",
  );
  expect(searched).toBe(0);

  await user.click(within(dialog).getByRole("button", { name: SELECTION_SEARCH }));
  expect(searched).toBe(1);
  expect(screen.queryByRole("dialog")).toBeNull();
});

test("cancelling the search confirmation sends nothing", async () => {
  const user = userEvent.setup();
  let searched = 0;
  barWithOneTicked(
    null,
    () => undefined,
    () => {
      searched++;
    },
  );

  await user.click(screen.getByRole("button", { name: SELECTION_SEARCH }));
  await user.click(
    within(screen.getByRole("dialog", { name: SELECTION_SEARCH })).getByRole("button", {
      name: "Cancel",
    }),
  );

  expect(screen.queryByRole("dialog")).toBeNull();
  expect(searched).toBe(0);
});

test("every verb is unavailable while a setup check fails, and names that reason", async () => {
  const user = userEvent.setup();
  const reason =
    "Whisparr Sync setup is not finished. This check failed: Import webhook. The Whisparr Sync settings say what to change.";
  let pressed = 0;
  barWithOneTicked(reason, () => {
    pressed++;
  });

  for (const verb of [SELECTION_MONITOR, SELECTION_UNMONITOR, SELECTION_SEARCH]) {
    const control = screen.getByRole<HTMLButtonElement>("button", { name: `${verb} ${reason}` });
    expect(control.disabled, verb).toBe(true);
    expect(control.title, verb).toBe(reason);
  }
  await user.click(screen.getByRole("button", { name: `${SELECTION_MONITOR} ${reason}` }));
  expect(pressed).toBe(0);
});
