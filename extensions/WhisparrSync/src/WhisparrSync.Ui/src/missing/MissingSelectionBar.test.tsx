// @vitest-environment jsdom
// The bar's verbs are the same verbs the entity menu and the batch overlay offer, so they draw the
// shared table's marks.
import { afterEach, expect, test, vi } from "vitest";
import { useState } from "react";
import { cleanup, render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { VERB_LABEL, WAITING_FOR_WHISPARR } from "../common/ui/copy";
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
  onMonitor: () => void = () => undefined,
  onSearch: () => void = () => undefined,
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
      coveLinks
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

  expect(markIn(screen.getByRole("button", { name: VERB_LABEL.monitor }))).toBe(
    tableMark("monitor"),
  );
});

test("the bar draws the unmonitor verb's own mark", () => {
  barWithOneTicked();

  expect(markIn(screen.getByRole("button", { name: VERB_LABEL.unmonitor }))).toBe(
    tableMark("unmonitor"),
  );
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
        coveLinks
      />
    );
  }

  render(<Harness />);
  const before = markIn(screen.getByRole("button", { name: VERB_LABEL.monitor }));
  await user.click(screen.getByRole("button", { name: VERB_LABEL.monitor }));
  await user.click(
    within(screen.getByRole("dialog")).getByRole("button", { name: VERB_LABEL.monitor }),
  );

  const waiting = (label: string) =>
    screen.getByRole("button", { name: `${label}. ${WAITING_FOR_WHISPARR}` });
  expect(markIn(waiting(VERB_LABEL.monitor))).not.toBe(before);
  expect(markIn(waiting(VERB_LABEL.unmonitor))).toBe(tableMark("unmonitor"));
});

// The two verbs that download state what they cost before anything is sent.
test.each([
  {
    verb: "monitor" as const,
    message:
      "This covers 3 scenes. Whisparr monitors each one it has and downloads it when your indexers offer it.",
  },
  {
    verb: "search" as const,
    message:
      "This covers 3 scenes. Whisparr searches for each selected scene that it has and downloads what it finds. That uses indexer traffic and disk.",
  },
])(
  "$verb states the count and what it costs, and sends only once confirmed",
  async ({ verb, message }) => {
    const user = userEvent.setup();
    const sent: string[] = [];
    barWithOneTicked(
      null,
      () => sent.push("monitor"),
      () => sent.push("search"),
      new Set(["s-1", "s-2", "s-3"]),
    );

    await user.click(screen.getByRole("button", { name: VERB_LABEL[verb] }));

    const dialog = screen.getByRole("dialog", { name: VERB_LABEL[verb] });
    expect(dialog.textContent).toContain(message);
    expect(sent).toEqual([]);

    await user.click(within(dialog).getByRole("button", { name: VERB_LABEL[verb] }));
    expect(sent).toEqual([verb]);
    expect(screen.queryByRole("dialog")).toBeNull();
  },
);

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

  await user.click(screen.getByRole("button", { name: VERB_LABEL.search }));
  await user.click(
    within(screen.getByRole("dialog", { name: VERB_LABEL.search })).getByRole("button", {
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

  for (const verb of [VERB_LABEL.monitor, VERB_LABEL.unmonitor, VERB_LABEL.search]) {
    const control = screen.getByRole("button", { name: `${verb}. ${reason}` });
    expect(control.getAttribute("aria-disabled"), verb).toBe("true");
    expect(control.title, verb).toBe(`${verb}. ${reason}`);
  }
  await user.click(screen.getByRole("button", { name: `${VERB_LABEL.monitor}. ${reason}` }));
  expect(screen.queryByRole("dialog")).toBeNull();
  expect(pressed).toBe(0);
});
