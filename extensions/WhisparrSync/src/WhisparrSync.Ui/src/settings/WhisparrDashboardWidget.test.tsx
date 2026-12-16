// @vitest-environment jsdom
import { afterEach, beforeEach, expect, test, vi } from "vitest";
import { act, cleanup, render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { callsTo, jsonResponse, onRoute, resetHost } from "../common/lib/testHost";
import { withQueryClient } from "../common/lib/testQueryClient";
import { SETUP_READY, answerSetup, setupFailing } from "../common/lib/testSetup";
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
  onRoute("GET", "activity", activity);
  render(withQueryClient(<WhisparrDashboardWidget onNavigate={onNavigate} />));
}

async function lines(waitFor: string): Promise<(string | null)[]> {
  await screen.findByText(waitFor);
  return screen.getAllByRole("listitem").map((item) => item.textContent);
}

test("a set up instance states its queue and the last import", async () => {
  mount({ queueCount: 3, lastImportAtUtc: LAST_IMPORT });

  expect(await lines("3 queue items.")).toEqual([
    "Whisparr Sync is set up.",
    "3 queue items.",
    "Last import: 14 Mar 2026.",
  ]);
});

test.each([
  [0, "Queue is empty."],
  [1, "1 queue item."],
  [1234, "1,234 queue items."],
])("a queue of %i reads in Whisparr's words: %s", async (queueCount, sentence) => {
  mount({ queueCount, lastImportAtUtc: null });

  expect(await screen.findByText(sentence)).not.toBeNull();
});

test("an instance not set up names the failed check and no queue", async () => {
  mount({ queueCount: null, lastImportAtUtc: null }, NOT_CONNECTED);

  expect(await lines("No import has reached Cove yet.")).toEqual([
    "Whisparr Sync is not set up. This check failed: Whisparr connection. Settings → Extensions → Whisparr Sync says what to change.",
    "No import has reached Cove yet.",
  ]);
  expect(
    screen
      .getByRole("link", { name: "Settings → Extensions → Whisparr Sync" })
      .getAttribute("href"),
  ).toBe("/settings/whisparr-sync");
});

test("an instance whose webhook check failed still states the queue it read", async () => {
  mount(
    { queueCount: 3, lastImportAtUtc: null },
    setupFailing({ kind: "callback", subject: null, reason: "notRegistered", agreement: null }),
  );

  expect(await lines("3 queue items.")).toEqual([
    "Whisparr Sync is not set up. This check failed: Import webhook. Settings → Extensions → Whisparr Sync says what to change.",
    "3 queue items.",
    "No import has reached Cove yet.",
  ]);
});

test("a failed read while the setup is incomplete adds no queue line", async () => {
  mount(() => jsonResponse({}, 500), NOT_CONNECTED);

  await screen.findByText((text) => text.startsWith("Whisparr Sync is not set up."));
  await act(() => Promise.resolve());

  expect(callsTo("GET", "activity")).toHaveLength(1);
  expect(screen.getAllByRole("listitem")).toHaveLength(1);
});

test("a queue not read while Whisparr was unreachable is read again once the setup passes", async () => {
  vi.useFakeTimers({ shouldAdvanceTime: true });
  try {
    mount(
      { queueCount: null, lastImportAtUtc: null },
      setupFailing({ kind: "connection", subject: null, reason: "unreachable", agreement: null }),
    );
    await screen.findByText("No import has reached Cove yet.");

    answerSetup(SETUP_READY);
    onRoute("GET", "activity", { queueCount: 3, lastImportAtUtc: null });
    await act(() => vi.advanceTimersByTimeAsync(5_000));
    await screen.findByText("Whisparr Sync is set up.");
    await act(() => vi.advanceTimersByTimeAsync(5_000));

    expect(await screen.findByText("3 queue items.")).not.toBeNull();
  } finally {
    vi.useRealTimers();
  }
});

test.each([
  ["Whisparr gave no count", () => jsonResponse({ queueCount: null, lastImportAtUtc: null })],
  ["the route failed", () => jsonResponse({}, 500)],
])("a queue that was not read is not shown as empty: %s", async (_, reply) => {
  mount(reply);

  expect(
    await screen.findByText("Cove can't read Whisparr's queue. Try again shortly."),
  ).not.toBeNull();
  expect(screen.queryByText("Queue is empty.")).toBeNull();
});

test("the settings link opens this extension's settings tab", async () => {
  const user = userEvent.setup();
  const onNavigate = vi.fn();
  mount({ queueCount: 0, lastImportAtUtc: null }, undefined, onNavigate);

  await user.click(screen.getByRole("button", { name: "Open Whisparr Sync settings" }));

  expect(onNavigate).toHaveBeenCalledWith({ page: "settings", detailTab: "whisparr-sync" });
});
