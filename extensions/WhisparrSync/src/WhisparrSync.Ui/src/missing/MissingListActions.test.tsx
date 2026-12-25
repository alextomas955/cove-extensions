// @vitest-environment jsdom
import { afterEach, expect, test } from "vitest";
import { cleanup, render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { missingPage } from "../common/lib/testMissing";
import { MissingListActions } from "./MissingListActions";
import {
  ACTION_REFRESH,
  MISSING_LIST_IS_BEING_READ,
  MISSING_MONITOR_ALL,
  MISSING_UNMONITOR_ALL,
  MONITOR_ALL_HAS_NOTHING_TO_MARK,
  MONITOR_ALL_LIST_NOT_READ,
  WAITING_FOR_WHISPARR,
} from "../common/ui/copy";
import type { AsyncRead } from "../common/ui/asyncRegionLogic";
import type { MissingPageView } from "../wire";

const READ: AsyncRead = { reading: false, failed: false, hasContent: true };

const NOT_YET_READ: AsyncRead = { reading: true, failed: false, hasContent: false };

afterEach(cleanup);

interface Over {
  kind?: "studio" | "performer" | "tag";
  catalogueSize?: number;
  view?: Partial<MissingPageView>;
  runUnderWay?: boolean;
  read?: AsyncRead;
  noCatalogue?: boolean;
  pageIsOutgoing?: boolean;
  onRefresh?: () => void;
}

function mountActions(...drawn: Parameters<typeof actions>) {
  return render(actions(...drawn));
}

function actions(
  over: Over = {},
  onMonitorAll: () => void = () => undefined,
  setupReason: string | null = null,
  onUnmonitorAll: () => void = () => undefined,
) {
  return (
    <MissingListActions
      onRefresh={over.onRefresh ?? (() => undefined)}
      onMonitorAll={onMonitorAll}
      onUnmonitorAll={onUnmonitorAll}
      setupReason={setupReason}
      runUnderWay={over.runUnderWay ?? false}
      kind={over.kind ?? "studio"}
      read={over.read ?? READ}
      pageIsOutgoing={over.pageIsOutgoing ?? false}
      provider="StashDB"
      catalogue={
        over.noCatalogue === true
          ? undefined
          : {
              ...missingPage(),
              catalogueSize: over.catalogueSize ?? 0,
              ...over.view,
            }
      }
    />
  );
}

test("the whole-catalogue control confirms with the catalogue's own figure before it sends", async () => {
  const user = userEvent.setup();
  const started: number[] = [];
  mountActions({ catalogueSize: 665 }, () => started.push(1));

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
    mountActions({ catalogueSize, view: { unmatchedVideos } });

    await user.click(screen.getByRole("button", { name: MISSING_MONITOR_ALL }));
    expect(screen.getByRole("dialog").textContent).toContain(warning);
    await user.click(screen.getByRole("button", { name: "Cancel" }));

    await user.click(screen.getByRole("button", { name: MISSING_UNMONITOR_ALL }));
    expect(screen.getByRole("dialog").textContent).not.toContain("you already have");
  },
);

test("unmonitor all confirms with its own sentence and sends only the unmonitor", async () => {
  const user = userEvent.setup();
  const monitored: number[] = [];
  const unmonitored: number[] = [];
  mountActions(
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
  mountActions({ catalogueSize: 665 }, () => started.push(1));

  await user.click(screen.getByRole("button", { name: MISSING_MONITOR_ALL }));
  const dialog = screen.getByRole("dialog", { name: MISSING_MONITOR_ALL });
  await user.click(within(dialog).getByRole("button", { name: "Cancel" }));

  expect(screen.queryByRole("dialog")).toBeNull();
  expect(started).toEqual([]);
});

test("a tag page draws no whole-catalogue control at all", () => {
  const { container } = mountActions({ kind: "tag" });

  expect(screen.queryByRole("button", { name: MISSING_MONITOR_ALL })).toBeNull();
  expect(screen.queryByRole("button", { name: MISSING_UNMONITOR_ALL })).toBeNull();
  expect(container.textContent).not.toContain(MISSING_MONITOR_ALL);
  expect(container.textContent).not.toContain(MISSING_UNMONITOR_ALL);
});

test("a performer page offers an enabled whole-catalogue control", () => {
  mountActions({ kind: "performer", catalogueSize: 12 });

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
  mountActions(over, () => {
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
  mountActions({ catalogueSize: 12, runUnderWay: true });

  for (const label of [MISSING_MONITOR_ALL, MISSING_UNMONITOR_ALL]) {
    const control = screen.getByRole("button", { name: `${label}. ${WAITING_FOR_WHISPARR}` });
    expect(control.getAttribute("aria-disabled"), label).toBe("true");
  }
});

test("monitor all is unavailable while a setup check fails, and names that reason", async () => {
  const user = userEvent.setup();
  let pressed = 0;
  const reason =
    "Whisparr Sync setup is not finished. This check failed: Import webhook. The Whisparr Sync settings say what to change.";
  mountActions(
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

// The figure in the confirmation would be the earlier list's, and the request that follows carries
// the new narrowing.
test("a list still being read for a new search or filter holds both whole-catalogue controls", () => {
  mountActions({ catalogueSize: 665, pageIsOutgoing: true });

  for (const label of [MISSING_MONITOR_ALL, MISSING_UNMONITOR_ALL]) {
    const held = screen.getByRole("button", { name: `${label}. ${MISSING_LIST_IS_BEING_READ}` });
    expect(held.getAttribute("aria-disabled"), label).toBe("true");
  }
});

// Confirming sends the search and the filters in force now, so an earlier list's figure must not be
// there to confirm.
test("an open confirmation goes while a changed list is read, and stays away once that list is there", async () => {
  const user = userEvent.setup();
  const { rerender } = mountActions({ catalogueSize: 665 });
  await user.click(screen.getByRole("button", { name: MISSING_MONITOR_ALL }));
  expect(screen.getByRole("dialog").textContent).toContain("all 665 scenes in this list");

  rerender(actions({ catalogueSize: 665, pageIsOutgoing: true }));
  expect(screen.queryByRole("dialog")).toBeNull();

  rerender(actions({ catalogueSize: 12 }));
  expect(screen.queryByRole("dialog")).toBeNull();
});

// A Refresh can still be under way when the confirmation opens.
test.each([
  ["empty", { catalogueSize: 0 }],
  ["not read", { catalogueSize: 0, view: { refusal: "providerUnreachable" as const } }],
])("an open confirmation goes when the list turns out %s", async (_, over) => {
  const user = userEvent.setup();
  const { rerender } = mountActions({ catalogueSize: 665 });
  await user.click(screen.getByRole("button", { name: MISSING_MONITOR_ALL }));
  expect(screen.getByRole("dialog")).toBeDefined();

  rerender(actions(over));

  expect(screen.queryByRole("dialog")).toBeNull();
});

test("Refresh waits while the list is being read, and says so", async () => {
  let refreshed = 0;
  mountActions({
    noCatalogue: true,
    read: NOT_YET_READ,
    onRefresh: () => {
      refreshed++;
    },
  });

  const control = screen.getByRole("button", {
    name: `${ACTION_REFRESH}. ${MISSING_LIST_IS_BEING_READ}`,
  });
  expect(control.getAttribute("aria-disabled")).toBe("true");
  await userEvent.setup().click(control);
  expect(refreshed).toBe(0);
});
