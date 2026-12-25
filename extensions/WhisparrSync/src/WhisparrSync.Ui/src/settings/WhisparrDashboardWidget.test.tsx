// @vitest-environment jsdom
import { afterEach, beforeEach, expect, test, vi } from "vitest";
import { act, cleanup, render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { callsTo, jsonResponse, onRoute, resetHost } from "../common/lib/testHost";
import { withQueryClient } from "../common/lib/testQueryClient";
import { SETUP_READY, answerSetup, setupFailing, setupRenaming } from "../common/lib/testSetup";
import type { SetupCheckView, WhisparrActivityView } from "../wire";

vi.mock("@cove/runtime/api", () => import("../common/lib/testHost"));

const { WhisparrDashboardWidget } = await import("./WhisparrDashboardWidget");

beforeEach(() => {
  resetHost();
});

afterEach(cleanup);

// Over a day old, so it reads as a date rather than an age, and midday UTC, so every timezone
// within eleven hours of it reads the same date.
const LAST_IMPORT = "2026-03-14T12:00:00Z";

const NOT_CONNECTED = setupFailing({
  kind: "connection",
  subject: null,
  reason: "notConfigured",
  agreement: null,
});

function mount(
  activity: WhisparrActivityView | (() => Promise<Response>),
  setup?: SetupCheckView,
  onNavigate: (route: { page: string; detailTab: string }) => void = () => undefined,
): void {
  answerSetup(setup);
  onRoute("GET", "access", { canChangeWhisparr: true, canOpenSettings: true });
  onRoute("GET", "activity", activity);
  render(withQueryClient(<WhisparrDashboardWidget onNavigate={onNavigate} />));
}

// Each row as its label and value.
function rows(): string[] {
  const values = screen.getAllByRole("definition");
  return screen
    .getAllByRole("term")
    .map((term, at) => `${term.textContent}: ${values[at].textContent}`);
}

test("a set up instance states its queue and the last import", async () => {
  mount({ queueCount: 3, lastImportAtUtc: LAST_IMPORT });

  await screen.findByText("3 items");
  expect(rows()).toEqual(["Setup: Ready", "Queue: 3 items", "Last import: 14 Mar 2026"]);
});

test("each row shows its label and a pending value while its read has not answered", async () => {
  mount(() => new Promise<Response>(() => undefined));

  await screen.findByText("Ready");
  expect(rows()).toEqual(["Setup: Ready", "Queue: …", "Last import: …"]);
});

test.each([
  [false, "Setup: ReadyCove turned off Whisparr's file renaming because Renamer is on."],
  [true, "Setup: Ready"],
])(
  "the setup row says that Whisparr's renaming went off until it is dismissed: %s",
  async (acknowledged, setup) => {
    mount(
      { queueCount: 3, lastImportAtUtc: null },
      setupRenaming({ renamerActive: true, renameScenesTurnedOff: true, acknowledged }),
    );

    await screen.findByText("3 items");
    expect(rows()[0]).toBe(setup);
  },
);

test.each([
  [0, "Empty"],
  [1, "1 item"],
  [1234, "1,234 items"],
])("a queue of %i reads: %s", async (queueCount, value) => {
  mount({ queueCount, lastImportAtUtc: null });

  expect(await screen.findByText(value)).not.toBeNull();
});

test.each([
  ["connection", NOT_CONNECTED, "The Whisparr connection check failed."],
  [
    "webhook",
    setupFailing({ kind: "callback", subject: null, reason: "notRegistered", agreement: null }),
    "The Import webhook check failed.",
  ],
])(
  "an instance whose %s check failed shows only the setup row, naming the check",
  async (_, setup, named) => {
    mount({ queueCount: 3, lastImportAtUtc: null }, setup);

    await screen.findByText(named);
    expect(rows()).toEqual([`Setup: Not finished${named}`]);
  },
);

test.each([
  [500, "Could not read"],
  [
    403,
    "Your Cove account cannot read the Whisparr Sync setup. It needs the Videos view permission.",
  ],
])("a setup read answered %i is not shown as unfinished and reads: %s", async (status, value) => {
  mount({ queueCount: 3, lastImportAtUtc: null });
  onRoute("GET", "setup", () => jsonResponse({}, status));

  await screen.findByText(value);
  await screen.findByText("3 items");
  expect(rows()).toEqual([`Setup: ${value}`, "Queue: 3 items", "Last import: None yet"]);
  expect(screen.getByText(value).className).not.toContain("amber");
  expect(screen.getByRole("button", { name: "Open settings" }).className).not.toContain(
    "bg-accent",
  );
});

test("a failed read while the setup is incomplete is not read again", async () => {
  mount(() => jsonResponse({}, 500), NOT_CONNECTED);

  await screen.findByText("Not finished");
  await act(() => Promise.resolve());

  expect(callsTo("GET", "activity")).toHaveLength(1);
  expect(rows()).toHaveLength(1);
});

test("a queue not read while Whisparr was unreachable is read again once the setup passes", async () => {
  vi.useFakeTimers({ shouldAdvanceTime: true });
  try {
    mount(
      { queueCount: null, lastImportAtUtc: null },
      setupFailing({ kind: "connection", subject: null, reason: "unreachable", agreement: null }),
    );
    await screen.findByText("Not finished");

    answerSetup(SETUP_READY);
    onRoute("GET", "activity", { queueCount: 3, lastImportAtUtc: null });
    await act(() => vi.advanceTimersByTimeAsync(5_000));
    await screen.findByText("Ready");
    await act(() => vi.advanceTimersByTimeAsync(5_000));

    expect(await screen.findByText("3 items")).not.toBeNull();
  } finally {
    vi.useRealTimers();
  }
});

test.each([
  [
    "Whisparr gave no count",
    () => jsonResponse({ queueCount: null, lastImportAtUtc: null }),
    "Last import: None yet",
  ],
  ["the route failed", () => jsonResponse({}, 500), "Last import: Could not read"],
])("a queue that was not read is not shown as empty: %s", async (_, reply, lastImport) => {
  mount(reply);

  await screen.findByText("Ready");
  await screen.findAllByText("Could not read");
  expect(rows()).toEqual(["Setup: Ready", "Queue: Could not read", lastImport]);
});

test("a queue route that keeps failing is asked at growing waits, then left", async () => {
  vi.useFakeTimers({ shouldAdvanceTime: true });
  try {
    mount(() => jsonResponse({}, 500));
    await screen.findByText("Ready");
    await screen.findAllByText("Could not read");

    for (const [wait, expectedReads] of [
      [5_100, 2],
      [5_100, 2],
      [5_100, 3],
      [20_000, 4],
    ] as const) {
      await act(() => vi.advanceTimersByTimeAsync(wait));
      expect(callsTo("GET", "activity")).toHaveLength(expectedReads);
    }

    await act(() => vi.advanceTimersByTimeAsync(30 * 60_000));
    expect(callsTo("GET", "activity")).toHaveLength(13);
  } finally {
    vi.useRealTimers();
  }
});

test("the settings button opens this extension's settings tab", async () => {
  const user = userEvent.setup();
  const onNavigate = vi.fn();
  mount({ queueCount: 0, lastImportAtUtc: null }, undefined, onNavigate);

  await user.click(await screen.findByRole("button", { name: "Open settings" }));

  expect(onNavigate).toHaveBeenCalledWith({ page: "settings", detailTab: "whisparr-sync" });
});

test("an account Cove does not show the settings tab to is offered no way to it", async () => {
  mount({ queueCount: 0, lastImportAtUtc: null });
  onRoute("GET", "access", { canChangeWhisparr: false, canOpenSettings: false });

  await screen.findByText("Empty");
  await waitFor(() => {
    expect(callsTo("GET", "access")).toHaveLength(1);
  });
  await act(() => Promise.resolve());

  expect(screen.queryByRole("button", { name: "Open settings" })).toBeNull();
});
