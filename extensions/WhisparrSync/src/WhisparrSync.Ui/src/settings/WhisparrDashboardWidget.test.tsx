// @vitest-environment jsdom
import { afterEach, beforeEach, expect, test, vi } from "vitest";
import { act, cleanup, render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { callsTo, jsonResponse, onRoute, resetHost } from "../common/lib/testHost";
import { withQueryClient } from "../common/lib/testQueryClient";
import { SETUP_READY, answerSetup, setupFailing, setupRenaming } from "../common/lib/testSetup";
import type { SetupCheckView, WhisparrActivityView } from "../wire";

const navigateToUrl = vi.hoisted(() => vi.fn((_url: string) => true));
vi.mock("@cove/runtime/components", () => ({ navigateToUrl }));
vi.mock("@cove/runtime/api", () => import("../common/lib/testHost"));

const { WhisparrDashboardWidget } = await import("./WhisparrDashboardWidget");

beforeEach(() => {
  resetHost();
  navigateToUrl.mockClear();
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

const UNREACHABLE = setupFailing({
  kind: "connection",
  subject: null,
  reason: "unreachable",
  agreement: null,
});

const WEBHOOK_FAILS = setupFailing({
  kind: "callback",
  subject: null,
  reason: "notRegistered",
  agreement: null,
});

function mount(
  activity: WhisparrActivityView | (() => Promise<Response>),
  setup?: SetupCheckView,
  canOpenSettings = true,
): void {
  answerSetup(setup);
  onRoute("GET", "access", { canChangeWhisparr: true, canOpenSettings });
  onRoute("GET", "activity", activity);
  render(withQueryClient(<WhisparrDashboardWidget />));
}

// Each value as its label and what it reads.
function rows(): string[] {
  const values = screen.queryAllByRole("definition");
  return screen
    .queryAllByRole("term")
    .map((term, at) => `${term.textContent}: ${values[at].textContent}`);
}

test("a set up instance states its queue and the last import", async () => {
  mount({ queueCount: 3, lastImportAtUtc: LAST_IMPORT });

  await screen.findByText("3 items");
  expect(rows()).toEqual(["Queue: 3 items", "Last import: 14 Mar 2026"]);
});

test("the values stay pending until the setup answers, so no notice replaces them", async () => {
  mount({ queueCount: 3, lastImportAtUtc: LAST_IMPORT });
  onRoute("GET", "setup", () => new Promise<Response>(() => undefined));

  await screen.findByRole("link", { name: "Open settings" });
  await waitFor(() => {
    expect(callsTo("GET", "activity")).toHaveLength(1);
  });
  await act(() => Promise.resolve());

  expect(rows()).toEqual(["Queue: …", "Last import: …"]);
});

const RENAMING_WENT_OFF = "Cove turned off Whisparr's file renaming because Renamer is on.";

test.each([
  [false, 1],
  [true, 0],
])(
  "the widget says that Whisparr's renaming went off until it is dismissed: %s",
  async (acknowledged, times) => {
    mount(
      { queueCount: 3, lastImportAtUtc: null },
      setupRenaming({ renamerActive: true, renameScenesTurnedOff: true, acknowledged }),
    );

    await screen.findByText("3 items");
    expect(screen.queryAllByText(RENAMING_WENT_OFF)).toHaveLength(times);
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
  ["Whisparr is not connected", null, NOT_CONNECTED],
  ["Whisparr Sync setup is not finished", "The Import webhook check failed.", WEBHOOK_FAILS],
  [
    "Whisparr Sync setup is not finished",
    "The Whisparr connection check failed.",
    setupFailing({ kind: "connection", subject: null, reason: "keyRejected", agreement: null }),
  ],
])("only the notice stands in the widget: %s %s", async (title, body, setup) => {
  const user = userEvent.setup();
  mount({ queueCount: 3, lastImportAtUtc: null }, setup);

  const notice = await screen.findByRole("region", { name: title });
  await user.click(await within(notice).findByRole("button", { name: "Open settings" }));

  expect(notice.textContent).toBe(`${title}${body ?? ""}Open settings`);
  expect(navigateToUrl.mock.calls).toEqual([["/settings/whisparr-sync"]]);
  expect(rows()).toEqual([]);
  expect(screen.queryByRole("link")).toBeNull();
});

test("a setup that could not be read is not shown as unfinished", async () => {
  mount({ queueCount: 3, lastImportAtUtc: null });
  onRoute("GET", "setup", () => jsonResponse({}, 500));

  await screen.findByText("3 items");
  expect(rows()).toEqual(["Setup: Could not read", "Queue: 3 items", "Last import: None yet"]);
  expect(await screen.findByRole("link", { name: "Open settings" })).toBeTruthy();
});

test("an account that may not read the setup gets one sentence and no way to the settings", async () => {
  mount({ queueCount: 3, lastImportAtUtc: null });
  onRoute("GET", "setup", () => jsonResponse({}, 403));

  await screen.findByText(
    "Your Cove account cannot read the Whisparr Sync setup. It needs the Videos view permission.",
  );
  await waitFor(() => {
    expect(callsTo("GET", "access")).toHaveLength(1);
  });
  await act(() => Promise.resolve());

  expect(rows()).toEqual([]);
  expect(screen.queryByRole("link")).toBeNull();
});

test("Try again reads the setup again, is unavailable meanwhile, and reads the queue after it", async () => {
  const user = userEvent.setup();
  let answer: () => void = () => undefined;
  mount({ queueCount: null, lastImportAtUtc: null }, UNREACHABLE);
  const notice = await screen.findByRole("region", { name: "Cove could not reach Whisparr" });
  expect(notice.textContent).toContain("Check that Whisparr is running.");
  expect(await screen.findByRole("link", { name: "Open settings" })).toBeTruthy();
  onRoute(
    "POST",
    "setup/read-again",
    () =>
      new Promise<Response>((resolve) => {
        answer = () => {
          void jsonResponse(SETUP_READY).then(resolve);
        };
      }),
  );
  onRoute("GET", "activity", { queueCount: 3, lastImportAtUtc: null });

  await user.click(within(notice).getByRole("button", { name: "Try again" }));
  const waiting = await screen.findByRole("button", {
    name: "Try again. Cove is waiting for Whisparr.",
  });
  expect(waiting.getAttribute("aria-disabled")).toBe("true");
  answer();

  expect(await screen.findByText("3 items")).toBeTruthy();
  expect(screen.queryByRole("region", { name: "Cove could not reach Whisparr" })).toBeNull();
});

test("a failed read while the setup is incomplete is not read again", async () => {
  mount(() => jsonResponse({}, 500), NOT_CONNECTED);

  await screen.findByText("Whisparr is not connected");
  await act(() => Promise.resolve());

  expect(callsTo("GET", "activity")).toHaveLength(1);
});

test("a queue not read while Whisparr was unreachable is read again once the setup passes", async () => {
  vi.useFakeTimers({ shouldAdvanceTime: true });
  try {
    mount({ queueCount: null, lastImportAtUtc: null }, UNREACHABLE);
    await screen.findByText("Cove could not reach Whisparr");

    answerSetup(SETUP_READY);
    onRoute("GET", "activity", { queueCount: 3, lastImportAtUtc: null });
    await act(() => vi.advanceTimersByTimeAsync(5_000));
    await screen.findByText("Could not read");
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

  await screen.findAllByText("Could not read");
  expect(rows()).toEqual(["Queue: Could not read", lastImport]);
});

test("a queue route that keeps failing is asked at growing waits, then left", async () => {
  vi.useFakeTimers({ shouldAdvanceTime: true });
  try {
    mount(() => jsonResponse({}, 500));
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

test("the header link opens this extension's settings tab", async () => {
  const user = userEvent.setup();
  mount({ queueCount: 0, lastImportAtUtc: null });

  await user.click(await screen.findByRole("link", { name: "Open settings" }));

  expect(navigateToUrl.mock.calls).toEqual([["/settings/whisparr-sync"]]);
});

test.each([
  ["a finished setup", SETUP_READY, "Empty"],
  ["an unfinished one", WEBHOOK_FAILS, "The Import webhook check failed."],
])(
  "an account Cove does not show the settings tab to is offered no way to it on %s",
  async (_, setup, shown) => {
    mount({ queueCount: 0, lastImportAtUtc: null }, setup, false);

    await screen.findByText(shown);
    await waitFor(() => {
      expect(callsTo("GET", "access")).toHaveLength(1);
    });
    await act(() => Promise.resolve());

    expect(screen.queryByText("Open settings")).toBeNull();
  },
);
