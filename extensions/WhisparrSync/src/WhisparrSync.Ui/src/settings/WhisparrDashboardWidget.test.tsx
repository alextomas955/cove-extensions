// @vitest-environment jsdom
import { beforeEach, expect, test, vi } from "vitest";
import { act, render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import {
  callsTo,
  errorAnswer,
  neverAnswers,
  onRoute,
  type RouteAnswer,
  webPageAnswer,
} from "../common/lib/testHost";
import { withQueryClient } from "@cove-extensions/ui-shared/testQueryClient";
import {
  FULL_ACCESS,
  permissionDenial,
  SETUP_READY,
  setupFailing,
  setupRenaming,
} from "../common/lib/testAnswers";
import { answerSetup } from "../common/lib/testSetup";
import type { AccessView, SetupCheckView } from "../wire";
import { WhisparrDashboardWidget } from "./WhisparrDashboardWidget";

const navigateToUrl = vi.hoisted(() => vi.fn((_url: string) => true));
vi.mock("@cove/runtime/components", () => ({ navigateToUrl }));

beforeEach(() => {
  navigateToUrl.mockClear();
});

// Over a day old, so it reads as a date rather than an age, and midday UTC, so every timezone
// within eleven hours of it reads the same date.
const LAST_IMPORT = "2026-03-14T12:00:00Z";

// Below the URL base Whisparr is served under.
const PAGES = {
  queue: "https://media.example/whisparr/activity/queue",
  wanted: "https://media.example/whisparr/wanted/missing",
  calendar: "https://media.example/whisparr/calendar",
};

const NOT_CONNECTED = setupFailing({ kind: "connection", reason: "notConfigured" });

const UNREACHABLE = setupFailing({ kind: "connection", reason: "unreachable" });

const WEBHOOK_FAILS = setupFailing({ kind: "callback", reason: "notRegistered" });

const BINS = "/api/videos/match-results/bins";

function mount(
  activity: RouteAnswer<"GET", "activity">,
  setup?: SetupCheckView,
  access: Partial<AccessView> = {},
): void {
  answerSetup(setup);
  onRoute("GET", "access", { ...FULL_ACCESS, ...access });
  onRoute("GET", "activity", activity);
  onRoute("POST", BINS, []);
  render(withQueryClient(<WhisparrDashboardWidget />));
}

function rows(): string[] {
  const values = screen.queryAllByRole("definition");
  return screen
    .queryAllByRole("term")
    .map((term, at) => `${term.textContent}: ${values[at].textContent}`);
}

test("a set up instance states its queue and the last import", async () => {
  mount({ queueCount: 3, lastImportAtUtc: LAST_IMPORT, pages: PAGES });

  await screen.findByText("3 items");
  expect(rows()).toEqual(["Queue: 3 items", "Last import: 14 Mar 2026"]);
});

test.each([
  ["the setup is finished", undefined, 3],
  ["the setup could not be read", errorAnswer(500), 3],
  ["the queue could not be read", undefined, null],
])("the widget opens Whisparr's own pages in a new tab: %s", async (_, setup, queueCount) => {
  mount({ queueCount, lastImportAtUtc: null, pages: PAGES });
  if (setup !== undefined) onRoute("GET", "setup", setup);

  await screen.findByRole("link", { name: "Open Queue in Whisparr" });

  const links = screen.getAllByRole("link").filter((link) => link.hasAttribute("target"));
  expect(
    links.map((link) => [
      link.getAttribute("aria-label"),
      link.textContent,
      link.getAttribute("href"),
    ]),
  ).toEqual([
    ["Open Queue in Whisparr", "Queue", PAGES.queue],
    ["Open Wanted in Whisparr", "Wanted", PAGES.wanted],
    ["Open Calendar in Whisparr", "Calendar", PAGES.calendar],
  ]);
  expect(links.map((link) => link.getAttribute("rel"))).toEqual(Array(3).fill("noreferrer"));
});

test("the values stay pending until the setup answers, so no notice replaces them", async () => {
  mount({ queueCount: 3, lastImportAtUtc: LAST_IMPORT, pages: PAGES });
  onRoute("GET", "setup", neverAnswers);

  await screen.findByRole("link", { name: "Open settings" });
  await waitFor(() => expect(callsTo("GET", "activity")).toHaveLength(1));
  await act(() => Promise.resolve());

  expect(rows()).toEqual(["Queue: …", "Last import: …"]);
  expect(screen.queryByText("Open in Whisparr")).toBeNull();
});

const RENAMING_WENT_OFF = "Cove turned off Whisparr's file renaming because Renamer is on.";

test.each([
  [false, 1],
  [true, 0],
])(
  "the widget says that Whisparr's renaming went off until it is dismissed: %s",
  async (acknowledged, times) => {
    mount(
      { queueCount: 3, lastImportAtUtc: null, pages: PAGES },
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
  mount({ queueCount, lastImportAtUtc: null, pages: PAGES });

  expect(await screen.findByText(value)).not.toBeNull();
});

test.each([
  ["Whisparr is not connected", null, NOT_CONNECTED],
  [
    "Whisparr is too old for Whisparr Sync",
    "Update Whisparr to the latest version.",
    setupFailing({ kind: "connection", reason: "versionTooOld" }),
  ],
  ["Whisparr Sync setup is not finished", "The Import webhook check failed.", WEBHOOK_FAILS],
  [
    "Whisparr Sync setup is not finished",
    "The Whisparr connection check failed.",
    setupFailing({ kind: "connection", reason: "keyRejected" }),
  ],
])("only the notice stands in the widget: %s %s", async (title, body, setup) => {
  const user = userEvent.setup();
  mount({ queueCount: 3, lastImportAtUtc: null, pages: PAGES }, setup);

  const notice = await screen.findByRole("region", { name: title });
  await user.click(await within(notice).findByRole("button", { name: "Open settings" }));

  expect(notice.textContent).toBe(`${title}${body ?? ""}Open settings`);
  expect(navigateToUrl.mock.calls).toEqual([["/settings/whisparr-sync"]]);
  expect(rows()).toEqual([]);
  expect(screen.queryByRole("link")).toBeNull();
});

test("a setup that could not be read is not shown as unfinished", async () => {
  mount({ queueCount: 3, lastImportAtUtc: null, pages: PAGES });
  onRoute("GET", "setup", errorAnswer(500));

  await screen.findByText("3 items");
  expect(rows()).toEqual(["Setup: Could not read", "Queue: 3 items", "Last import: None yet"]);
  expect(await screen.findByRole("link", { name: "Open settings" })).toBeTruthy();
});

test("an account that may not read the setup gets one sentence and no way to the settings", async () => {
  mount({ queueCount: 3, lastImportAtUtc: null, pages: PAGES });
  onRoute("GET", "setup", errorAnswer(403, permissionDenial("videos.read")));

  await screen.findByText("You need the Videos view permission to see the Whisparr Sync setup.");
  await waitFor(() => expect(callsTo("GET", "access")).toHaveLength(1));
  await act(() => Promise.resolve());

  expect(rows()).toEqual([]);
  expect(screen.queryByRole("link")).toBeNull();
});

test("Try again reads the setup again, is unavailable meanwhile, and reads the queue after it", async () => {
  const user = userEvent.setup();
  const answer = Promise.withResolvers<SetupCheckView>();
  mount({ queueCount: null, lastImportAtUtc: null, pages: PAGES }, UNREACHABLE);
  const notice = await screen.findByRole("region", { name: "Cove could not reach Whisparr" });
  expect(notice.textContent).toContain("Check that Whisparr is running.");
  expect(await screen.findByRole("link", { name: "Open settings" })).toBeTruthy();
  onRoute("POST", "setup/read-again", () => answer.promise);
  onRoute("GET", "activity", {
    queueCount: 3,
    lastImportAtUtc: null,

    pages: PAGES,
  });

  await user.click(within(notice).getByRole("button", { name: "Try again" }));
  const waiting = await screen.findByRole("button", {
    name: "Try again. Waiting for Whisparr.",
  });
  expect(waiting.getAttribute("aria-disabled")).toBe("true");
  answer.resolve(SETUP_READY);

  expect(await screen.findByText("3 items")).toBeTruthy();
  expect(screen.queryByRole("region", { name: "Cove could not reach Whisparr" })).toBeNull();
});

test("a failed read while the setup is incomplete is not read again", async () => {
  mount(errorAnswer(500), NOT_CONNECTED);

  await screen.findByText("Whisparr is not connected");
  await act(() => Promise.resolve());

  expect(callsTo("GET", "activity")).toHaveLength(1);
});

test("a queue not read while Whisparr was unreachable is read again once the setup passes", async () => {
  vi.useFakeTimers({ shouldAdvanceTime: true });
  mount({ queueCount: null, lastImportAtUtc: null, pages: PAGES }, UNREACHABLE);
  await screen.findByText("Cove could not reach Whisparr");

  answerSetup(SETUP_READY);
  onRoute("GET", "activity", {
    queueCount: 3,
    lastImportAtUtc: null,

    pages: PAGES,
  });
  await act(() => vi.advanceTimersByTimeAsync(5_000));
  await screen.findByText("Could not read");
  await act(() => vi.advanceTimersByTimeAsync(5_000));

  expect(await screen.findByText("3 items")).not.toBeNull();
});

test.each([
  [
    "Whisparr gave no count",
    { queueCount: null, lastImportAtUtc: null, pages: PAGES },
    "Last import: None yet",
  ],
  ["the route failed", errorAnswer(500), "Last import: Could not read"],
])("a queue that was not read is not shown as empty: %s", async (_, reply, lastImport) => {
  mount(reply);

  await screen.findAllByText("Could not read");
  expect(rows()).toEqual(["Queue: Could not read", lastImport]);
});

test("a queue route that keeps failing is asked at growing waits, then left", async () => {
  vi.useFakeTimers({ shouldAdvanceTime: true });
  mount(errorAnswer(500));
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
});

test("the header link opens this extension's settings tab", async () => {
  const user = userEvent.setup();
  mount({ queueCount: 0, lastImportAtUtc: null, pages: PAGES });

  await user.click(await screen.findByRole("link", { name: "Open settings" }));

  expect(navigateToUrl.mock.calls).toEqual([["/settings/whisparr-sync"]]);
});

test.each([
  ["a finished setup", SETUP_READY, "Empty"],
  ["an unfinished one", WEBHOOK_FAILS, "The Import webhook check failed."],
])(
  "an account Cove does not show the settings tab to is offered no way to it on %s",
  async (_, setup, shown) => {
    mount({ queueCount: 0, lastImportAtUtc: null, pages: PAGES }, setup, {
      canOpenSettings: false,
    });

    await screen.findByText(shown);
    await waitFor(() => expect(callsTo("GET", "access")).toHaveLength(1));
    await act(() => Promise.resolve());

    expect(screen.queryByText("Open settings")).toBeNull();
  },
);

const NOTHING_NEW = { queueCount: 0, lastImportAtUtc: null, pages: PAGES };

test.each([
  ["one", [{ outcome: "LinkQuestioned", fromPercent: 95, count: 1 }], "1 video"],
  [
    "several",
    [
      { outcome: "LinkQuestioned", fromPercent: 95, count: 2 },
      { outcome: "LinkQuestioned", fromPercent: 80, count: 1 },
      { outcome: "BelowThreshold", fromPercent: 80, count: 7 },
    ],
    "3 videos",
  ],
])("a line counts %s with a link in question and opens Cove's list", async (_, bins, shown) => {
  mount(NOTHING_NEW);
  onRoute("POST", BINS, bins);

  const link = await screen.findByRole("link", { name: `Link in question: ${shown}` });
  await userEvent.setup().click(link);

  const opened = new URL(navigateToUrl.mock.lastCall?.[0] ?? "", "http://cove");
  expect(opened.pathname).toBe("/videos");
  expect(opened.searchParams.get("view")).toBe("research");
  expect(opened.searchParams.get("q")).toBe("");
  expect(JSON.parse(opened.searchParams.get("filters") ?? "")).toEqual({
    researchOutcomeCriterion: { value: "LinkQuestioned", modifier: "EQUALS" },
  });
});

test.each([
  ["a finished setup", undefined, [], [RENAMING_WENT_OFF]],
  ["a setup that could not be read", errorAnswer(500), ["Setup"], []],
])("with %s, what needs the user stands first", async (_, answer, first, last) => {
  mount(NOTHING_NEW, setupRenaming({ renamerActive: true, renameScenesTurnedOff: true }));
  if (answer !== undefined) onRoute("GET", "setup", answer);
  onRoute("GET", "waiting/count", { downloads: 1, files: 0, hasUnlistedFiles: false });
  onRoute("POST", BINS, [{ outcome: "LinkQuestioned", fromPercent: 95, count: 2 }]);
  await screen.findByRole("link", { name: /^Waiting for you/ });
  await screen.findByRole("link", { name: /^Link in question/ });
  await screen.findByText("Open in Whisparr");

  const lines = ["Waiting for you", "Link in question", ...first, "Queue", "Open in Whisparr"];
  const text = document.body.textContent;
  const places = [...lines, ...last].map((line) => text.indexOf(line));
  expect(places).not.toContain(-1);
  expect(places).toEqual(places.toSorted((a, b) => a - b));
});

test.each([
  ["no link is in question", []],
  ["Cove has no such route", errorAnswer(404)],
  ["Cove answers with its own page", webPageAnswer()],
])("there is no line and no error where %s", async (_, answer) => {
  mount(NOTHING_NEW);
  onRoute("POST", BINS, answer);

  await waitFor(() => expect(callsTo("POST", BINS)).toHaveLength(1));
  await act(() => Promise.resolve());

  expect(rows()).toEqual(["Queue: Empty", "Last import: None yet"]);
  expect(screen.queryByText("Link in question")).toBeNull();
  expect(screen.queryByRole("alert")).toBeNull();
  expect(callsTo("POST", BINS)).toHaveLength(1);
});

test("Cove is not asked for the count where the account cannot edit videos", async () => {
  mount(NOTHING_NEW);
  onRoute("GET", "access", { ...FULL_ACCESS, canEditVideos: false });

  await screen.findByText("Open settings");
  await screen.findByText("Empty");

  expect(callsTo("POST", BINS)).toEqual([]);
});

test.each([
  [true, {}],
  [false, { canOpenSettings: false }],
  [false, { canConfigure: false }],
])("what waits is counted, and leads to the page: %s, with %o", async (may, access) => {
  mount({ queueCount: 3, lastImportAtUtc: null, pages: null }, SETUP_READY, access);
  onRoute("GET", "waiting/count", { downloads: 3, files: 6, hasUnlistedFiles: false });

  await screen.findByText(/^Waiting for you/, { selector: "p > span" });
  if (may) {
    const link = await screen.findByRole("link", {
      name: "Waiting for you: 3 downloads need a decision, 6 files not imported",
    });
    expect(link.getAttribute("href")).toBe("/settings/whisparr-sync?view=waiting");
  } else expect(screen.queryByRole("link", { name: /^Waiting/ })).toBeNull();
  expect(screen.getByText(/3 downloads need a decision, 6 files not imported/)).toBeDefined();
});

test.each([
  [
    "Cove did not read the downloads",
    { downloads: null, files: 3, hasUnlistedFiles: false },
    "3 files not imported. Cove could not read the downloads.",
  ],
  [
    "files are not listed",
    { downloads: 3, files: 3, hasUnlistedFiles: true },
    "3 downloads need a decision, at least 4 files not imported",
  ],
])("more can wait than Cove counted when %s", async (_, waiting, says) => {
  mount({ queueCount: 3, lastImportAtUtc: null, pages: null });
  onRoute("GET", "waiting/count", waiting);

  expect(await screen.findByRole("link", { name: `Waiting for you: ${says}` })).toBeDefined();
});
