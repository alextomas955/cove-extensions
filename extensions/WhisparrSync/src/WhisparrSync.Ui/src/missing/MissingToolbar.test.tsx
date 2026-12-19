// @vitest-environment jsdom
import { afterEach, expect, test, vi } from "vitest";
import { act, cleanup, render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { missingPage, PERFORMER, YEAR } from "../common/lib/testMissing";
import { MissingToolbar } from "./MissingToolbar";
import { searchSettleDelayMs } from "./missingToolbarLogic";
import { useMissingUrlState } from "./useMissingUrlState";
import {
  ACTION_REFRESH,
  MISSING_MONITOR_ALL,
  MISSING_SORT_MENU,
  MISSING_UNMONITOR_ALL,
  MONITOR_ALL_HAS_NOTHING_TO_MARK,
  WAITING_FOR_WHISPARR,
} from "../common/ui/copy";
import type { MissingFacetMenu, MissingPageView, MissingSortOption } from "../wire";

type ToolbarProps = Parameters<typeof MissingToolbar>[0];

// Stands in for the tab shell, which owns the address and hands the toolbar its view.
function OnTheAddress(props: Omit<ToolbarProps, "view" | "onView">) {
  const [view, setView] = useMissingUrlState();
  return <MissingToolbar {...props} view={view} onView={setView} />;
}

const SORTS: MissingSortOption[] = [{ value: "DATE-DESC", label: "Newest first" }];

afterEach(() => {
  cleanup();
  window.history.replaceState(null, "", "/");
});

function mountToolbar(
  facets: MissingFacetMenu[],
  over: {
    kind?: "studio" | "performer" | "tag";
    catalogueSize?: number;
    view?: Partial<MissingPageView>;
    runUnderWay?: boolean;
  } = {},
  onMonitorAll: () => void = () => undefined,
  setupReason: string | null = null,
  onUnmonitorAll: () => void = () => undefined,
) {
  return render(
    <OnTheAddress
      onRefresh={() => undefined}
      onMonitorAll={onMonitorAll}
      onUnmonitorAll={onUnmonitorAll}
      setupReason={setupReason}
      runUnderWay={over.runUnderWay ?? false}
      catalogue={{
        kind: over.kind ?? "studio",
        view: {
          ...missingPage({ facets, sorts: SORTS }),
          catalogueSize: over.catalogueSize ?? 0,
          ...over.view,
        },
      }}
    />,
  );
}

/** The option a dropdown is settled on, which is what a reader sees on the closed control. */
function valueShown(label: string): string | undefined {
  const dropdown = screen.getByRole<HTMLSelectElement>("combobox", { name: label });
  return dropdown.selectedOptions.item(0)?.textContent;
}

test("a dropdown offers the values the source handed it", () => {
  mountToolbar([YEAR]);

  const options = within(screen.getByRole("combobox", { name: "Year" }))
    .getAllByRole("option")
    .map((option) => option.textContent);

  expect(options).toContain("2024");
  expect(options).toContain("2023");
});

test("the whole-catalogue control confirms with the catalogue's own figure before it sends", async () => {
  const user = userEvent.setup();
  const started: number[] = [];
  mountToolbar([YEAR], { catalogueSize: 665 }, () => started.push(1));

  await user.click(screen.getByRole("button", { name: MISSING_MONITOR_ALL }));

  const dialog = screen.getByRole("dialog", { name: MISSING_MONITOR_ALL });
  expect(dialog.textContent).toContain("all 665 scenes in this list");
  expect(dialog.textContent).toContain("downloads each one when your indexers offer it");
  expect(started).toEqual([]);

  await user.click(within(dialog).getByRole("button", { name: MISSING_MONITOR_ALL }));
  expect(started).toEqual([1]);
});

test("unmonitor all confirms with its own sentence and sends only the unmonitor", async () => {
  const user = userEvent.setup();
  const monitored: number[] = [];
  const unmonitored: number[] = [];
  mountToolbar(
    [YEAR],
    { catalogueSize: 665 },
    () => monitored.push(1),
    null,
    () => unmonitored.push(1),
  );

  await user.click(screen.getByRole("button", { name: MISSING_UNMONITOR_ALL }));

  const dialog = screen.getByRole("dialog", { name: MISSING_UNMONITOR_ALL });
  expect(dialog.textContent).toContain(
    "Whisparr stops monitoring all 665 scenes in this list, across every page. Nothing is deleted.",
  );
  expect(unmonitored).toEqual([]);

  await user.click(within(dialog).getByRole("button", { name: MISSING_UNMONITOR_ALL }));
  expect(unmonitored).toEqual([1]);
  expect(monitored).toEqual([]);
});

test("cancelling the confirmation sends nothing", async () => {
  const user = userEvent.setup();
  const started: number[] = [];
  mountToolbar([YEAR], { catalogueSize: 665 }, () => started.push(1));

  await user.click(screen.getByRole("button", { name: MISSING_MONITOR_ALL }));
  const dialog = screen.getByRole("dialog", { name: MISSING_MONITOR_ALL });
  await user.click(within(dialog).getByRole("button", { name: "Cancel" }));

  expect(screen.queryByRole("dialog")).toBeNull();
  expect(started).toEqual([]);
});

test("a tag page draws no whole-catalogue control at all", () => {
  const { container } = mountToolbar([YEAR], { kind: "tag" });

  expect(screen.queryByRole("button", { name: MISSING_MONITOR_ALL })).toBeNull();
  expect(screen.queryByRole("button", { name: MISSING_UNMONITOR_ALL })).toBeNull();
  expect(container.textContent).not.toContain(MISSING_MONITOR_ALL);
  expect(container.textContent).not.toContain(MISSING_UNMONITOR_ALL);
});

function occurrences(text: string, needle: string): number {
  let count = 0;
  for (let i = text.indexOf(needle); i !== -1; i = text.indexOf(needle, i + needle.length)) {
    count += 1;
  }
  return count;
}

test("the bar states the range once", () => {
  const { container } = mountToolbar([YEAR], {
    view: { rangeFrom: 41, rangeTo: 80, catalogueSize: 272 },
  });

  expect(occurrences(container.textContent, "41–80 of 272")).toBe(1);
});

test("an empty catalogue is given no range", () => {
  const { container } = mountToolbar([YEAR]);

  expect(container.textContent).not.toContain(" of ");
});

test("a facet control names what the facet covers while nothing is picked in it", () => {
  mountToolbar([YEAR]);

  expect(valueShown("Year")).toBe("All year");
});

test("a facet control names the value in force once one is picked", () => {
  window.history.replaceState(null, "", "/?wsmFilters=year%3A2024");
  mountToolbar([YEAR]);

  expect(valueShown("Year")).toBe("2024");
});

test("the ordering control names the ordering in force", () => {
  mountToolbar([YEAR], { view: { sortInForce: "DATE-DESC" } });

  expect(valueShown(MISSING_SORT_MENU)).toBe("Newest first");
});

// jsdom applies no host stylesheet, so what a control draws is only readable from its classes.
// Naming no utility keeps this true whatever Cove spells them.
function fillUtilities(drawn: Element): string[] {
  return [...drawn.classList].filter(
    (name) => name.startsWith("bg-") || name.startsWith("shadow-"),
  );
}

// Refresh and Monitor all read no value, so they take no fill of their own. A dropdown is a
// field, and Cove fills one.
test("the actions draw no fill of their own, and the dropdowns do", () => {
  mountToolbar([YEAR], { catalogueSize: 665 });

  for (const label of [ACTION_REFRESH, MISSING_MONITOR_ALL]) {
    expect(
      fillUtilities(screen.getByRole("button", { name: label })),
      `${label} draws a fill`,
    ).toEqual([]);
  }

  expect(
    fillUtilities(screen.getByRole("combobox", { name: "Year" })).length,
    "the facet control draws no fill",
  ).toBeGreaterThan(0);
});

test("no year control is offered when the source provides no year facet", () => {
  mountToolbar([PERFORMER]);

  expect(screen.getByRole("combobox", { name: "Performer" })).toBeDefined();
  expect(screen.queryByRole("combobox", { name: "Year" })).toBeNull();
});

test("a performer page offers an enabled whole-catalogue control", () => {
  mountToolbar([PERFORMER], { kind: "performer", catalogueSize: 12 });

  expect(
    screen.getByRole<HTMLButtonElement>("button", { name: MISSING_MONITOR_ALL }).disabled,
  ).toBe(false);
});

// A search that matches nothing, an empty catalogue and a refused read all answer size 0.
test("an empty list disables both whole-catalogue controls and says why", () => {
  mountToolbar([YEAR], { catalogueSize: 0 });

  for (const label of [MISSING_MONITOR_ALL, MISSING_UNMONITOR_ALL]) {
    const control = screen.getByRole<HTMLButtonElement>("button", {
      name: `${label} ${MONITOR_ALL_HAS_NOTHING_TO_MARK}`,
    });
    expect(control.disabled, label).toBe(true);
  }
});

// A second run over the same list would overlap the one still marking it.
test("both whole-catalogue controls wait while a run this browser started is still going", () => {
  mountToolbar([YEAR], { catalogueSize: 12, runUnderWay: true });

  for (const label of [MISSING_MONITOR_ALL, MISSING_UNMONITOR_ALL]) {
    const control = screen.getByRole<HTMLButtonElement>("button", {
      name: `${label} ${WAITING_FOR_WHISPARR}`,
    });
    expect(control.disabled, label).toBe(true);
  }
});

// Fake timers, so the settle delay costs no wall-clock time. Only the two the settle delay uses:
// faking the whole set stops the test runner's own worker. They still advance with the wall clock,
// because Testing Library waits a real zero-delay timeout after every user action.
function typingWithFakeTimers() {
  vi.useFakeTimers({ toFake: ["setTimeout", "clearTimeout"], shouldAdvanceTime: true });
  return userEvent.setup({ advanceTimers: vi.advanceTimersByTime.bind(vi) });
}

function settle() {
  act(() => {
    vi.advanceTimersByTime(searchSettleDelayMs + 1);
  });
}

// The reader clears the search from outside the box: `MissingTab` offers that on an empty result,
// and the box must not write its own stale copy back after the settle delay.
test("clearing the search from outside the box leaves it cleared after the settle delay", async () => {
  const user = typingWithFakeTimers();
  try {
    const Shell = () => {
      const [view, setView] = useMissingUrlState();
      return (
        <>
          <MissingToolbar
            view={view}
            onView={setView}
            onRefresh={() => undefined}
            onMonitorAll={() => undefined}
            onUnmonitorAll={() => undefined}
            setupReason={null}
            runUnderWay={false}
          />
          <button
            type="button"
            onClick={() => {
              setView({ ...view, q: "", page: 1 });
            }}
          >
            Clear search
          </button>
        </>
      );
    };

    render(<Shell />);

    const box = screen.getByRole<HTMLInputElement>("textbox");
    await user.type(box, "harbor");
    settle();
    expect(window.location.search).toContain("harbor");

    await user.click(screen.getByRole("button", { name: "Clear search" }));
    settle();

    expect(window.location.search).not.toContain("harbor");
    expect(box.value).toBe("");
  } finally {
    vi.useRealTimers();
  }
});

// The control for the case above: the box is still the one that decides while a reader types.
test("a typed search is written once typing settles, and not before", async () => {
  const user = typingWithFakeTimers();
  try {
    render(
      <OnTheAddress
        onRefresh={() => undefined}
        onMonitorAll={() => undefined}
        onUnmonitorAll={() => undefined}
        setupReason={null}
        runUnderWay={false}
      />,
    );

    const box = screen.getByRole<HTMLInputElement>("textbox");
    await user.type(box, "harbor");
    expect(window.location.search).not.toContain("harbor");
    settle();

    expect(window.location.search).toContain("harbor");
    expect(box.value).toBe("harbor");
  } finally {
    vi.useRealTimers();
  }
});

test("monitor all is unavailable while a setup check fails, and names that reason", async () => {
  const user = userEvent.setup();
  let pressed = 0;
  const reason =
    "Whisparr Sync setup is not finished. This check failed: Import webhook. The Whisparr Sync settings say what to change.";
  mountToolbar(
    [YEAR],
    { catalogueSize: 12 },
    () => {
      pressed++;
    },
    reason,
  );

  const control = screen.getByRole<HTMLButtonElement>("button", {
    name: `${MISSING_MONITOR_ALL} ${reason}`,
  });
  expect(control.disabled).toBe(true);
  expect(control.title).toBe(reason);
  await user.click(control);
  expect(screen.queryByRole("dialog")).toBeNull();
  expect(pressed).toBe(0);
});
