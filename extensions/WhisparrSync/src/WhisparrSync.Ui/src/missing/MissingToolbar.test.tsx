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
  MISSING_LIST_IS_BEING_READ,
  MISSING_MONITOR_ALL,
  MISSING_SORT_MENU,
  MISSING_UNMONITOR_ALL,
  MONITOR_ALL_HAS_NOTHING_TO_MARK,
  MONITOR_ALL_LIST_NOT_READ,
  WAITING_FOR_WHISPARR,
} from "../common/ui/copy";
import type { AsyncRead } from "../common/ui/asyncRegionLogic";
import type { MissingFacetMenu, MissingPageView, MissingSortOption } from "../wire";

type ToolbarProps = Parameters<typeof MissingToolbar>[0];

// Stands in for the tab shell, which owns the address and hands the toolbar its view.
function OnTheAddress(props: Omit<ToolbarProps, "view" | "onView">) {
  const [view, setView] = useMissingUrlState();
  return <MissingToolbar {...props} view={view} onView={setView} />;
}

const SORTS: MissingSortOption[] = [{ value: "DATE-DESC", label: "Newest first" }];

const READ: AsyncRead = { reading: false, failed: false, hasContent: true };

const NOT_YET_READ: AsyncRead = { reading: true, failed: false, hasContent: false };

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
    read?: AsyncRead;
    noCatalogue?: boolean;
    listIsIncomplete?: boolean;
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
      kind={over.kind ?? "studio"}
      read={over.read ?? READ}
      pageIsOutgoing={false}
      listIsIncomplete={over.listIsIncomplete ?? false}
      provider="StashDB"
      catalogue={
        over.noCatalogue === true
          ? undefined
          : {
              ...missingPage({ facets, sorts: SORTS }),
              catalogueSize: over.catalogueSize ?? 0,
              ...over.view,
            }
      }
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

// Whisparr cannot be told which of the listed scenes the reader has, so it downloads them again.
test.each([
  [
    41,
    { count: 40, total: 153 },
    "This can download scenes you already have, because 40 of your 153 videos have no StashDB ID.",
  ],
  [
    1,
    { count: 1, total: 12 },
    "This can download a scene you already have, because 1 of your 12 videos has no StashDB ID.",
  ],
])(
  "monitoring %i listed scenes warns about the videos that cannot be matched, and unmonitoring does not",
  async (catalogueSize, videos, warning) => {
    const user = userEvent.setup();
    const unmatchedVideos = { ...videos, sourceDomain: "stashdb.org" };
    mountToolbar([YEAR], { catalogueSize, view: { unmatchedVideos } });

    await user.click(screen.getByRole("button", { name: MISSING_MONITOR_ALL }));
    expect(screen.getByRole("dialog").textContent).toContain(warning);
    await user.click(screen.getByRole("button", { name: "Cancel" }));

    await user.click(screen.getByRole("button", { name: MISSING_UNMONITOR_ALL }));
    expect(screen.getByRole("dialog").textContent).not.toContain("you already have");
  },
);

test("states no range over a list the notice above it calls incomplete", () => {
  const range = { rangeFrom: 1, rangeTo: 1 };
  const { unmount } = mountToolbar([YEAR], { catalogueSize: 1, view: range });
  expect(screen.getByRole("status").textContent).toBe("1–1 of 1");
  unmount();

  mountToolbar([YEAR], { catalogueSize: 1, view: range, listIsIncomplete: true });
  expect(screen.queryByRole("status")).toBeNull();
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

test("no year control is offered when the source provides no year facet", () => {
  mountToolbar([PERFORMER]);

  expect(screen.getByRole("combobox", { name: "Performer" })).toBeDefined();
  expect(screen.queryByRole("combobox", { name: "Year" })).toBeNull();
});

test("a performer page offers an enabled whole-catalogue control", () => {
  mountToolbar([PERFORMER], { kind: "performer", catalogueSize: 12 });

  expect(
    screen.getByRole("button", { name: MISSING_MONITOR_ALL }).getAttribute("aria-disabled"),
  ).toBeNull();
});

// A refused read answers size 0 as well, so the size alone would call an unread list empty.
test.each([
  ["an empty list", { catalogueSize: 0 }, MONITOR_ALL_HAS_NOTHING_TO_MARK],
  [
    "a refused read",
    { catalogueSize: 0, view: { refusal: "providerUnreachable" as const } },
    MONITOR_ALL_LIST_NOT_READ,
  ],
  [
    "a first read that failed",
    { noCatalogue: true, read: { reading: false, failed: true, hasContent: false } },
    MONITOR_ALL_LIST_NOT_READ,
  ],
  [
    "a first read still in flight",
    { noCatalogue: true, read: NOT_YET_READ },
    MISSING_LIST_IS_BEING_READ,
  ],
])("%s keeps both whole-catalogue controls visible and says why", async (_, over, reason) => {
  const user = userEvent.setup();
  let pressed = 0;
  mountToolbar([YEAR], over, () => {
    pressed++;
  });

  for (const label of [MISSING_MONITOR_ALL, MISSING_UNMONITOR_ALL]) {
    const control = screen.getByRole("button", { name: `${label}. ${reason}` });
    expect(control.getAttribute("aria-disabled"), label).toBe("true");
  }
  await user.click(screen.getByRole("button", { name: `${MISSING_MONITOR_ALL}. ${reason}` }));
  expect(screen.queryByRole("dialog")).toBeNull();
  expect(pressed).toBe(0);
});

// A second run over the same list would overlap the one still marking it.
test("both whole-catalogue controls wait while a run this browser started is still going", () => {
  mountToolbar([YEAR], { catalogueSize: 12, runUnderWay: true });

  for (const label of [MISSING_MONITOR_ALL, MISSING_UNMONITOR_ALL]) {
    const control = screen.getByRole("button", { name: `${label}. ${WAITING_FOR_WHISPARR}` });
    expect(control.getAttribute("aria-disabled"), label).toBe("true");
  }
});

test("Refresh waits while the list is being read, and says so", async () => {
  const user = userEvent.setup();
  let refreshed = 0;
  render(
    <OnTheAddress
      onRefresh={() => {
        refreshed++;
      }}
      onMonitorAll={() => undefined}
      onUnmonitorAll={() => undefined}
      setupReason={null}
      runUnderWay={false}
      kind="studio"
      read={NOT_YET_READ}
      pageIsOutgoing={false}
      listIsIncomplete={false}
      provider="StashDB"
    />,
  );

  const control = screen.getByRole("button", {
    name: `${ACTION_REFRESH}. ${MISSING_LIST_IS_BEING_READ}`,
  });
  expect(control.getAttribute("aria-disabled")).toBe("true");
  await user.click(control);
  expect(refreshed).toBe(0);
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
            kind="studio"
            read={READ}
            pageIsOutgoing={false}
            listIsIncomplete={false}
            provider="StashDB"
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

    const box = screen.getByRole<HTMLInputElement>("textbox", { name: "Search titles" });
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
        kind="studio"
        read={READ}
        pageIsOutgoing={false}
        listIsIncomplete={false}
        provider="StashDB"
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

  const control = screen.getByRole("button", { name: `${MISSING_MONITOR_ALL}. ${reason}` });
  expect(control.getAttribute("aria-disabled")).toBe("true");
  expect(control.title).toBe(`${MISSING_MONITOR_ALL}. ${reason}`);
  await user.click(control);
  expect(screen.queryByRole("dialog")).toBeNull();
  expect(pressed).toBe(0);
});

// The figure in the confirmation is the list's before the search, and the request that follows
// carries the search.
test("a search still settling holds both whole-catalogue controls", async () => {
  const user = typingWithFakeTimers();
  try {
    mountToolbar([YEAR], { catalogueSize: 665 });

    await user.type(screen.getByRole("textbox"), "harbor");
    for (const label of [MISSING_MONITOR_ALL, MISSING_UNMONITOR_ALL]) {
      const held = screen.getByRole("button", { name: `${label}. ${MISSING_LIST_IS_BEING_READ}` });
      expect(held.getAttribute("aria-disabled"), label).toBe("true");
    }

    settle();
    expect(
      screen.getByRole("button", { name: MISSING_MONITOR_ALL }).getAttribute("aria-disabled"),
    ).toBeNull();
  } finally {
    vi.useRealTimers();
  }
});
