// @vitest-environment jsdom
import { afterEach, expect, test, vi } from "vitest";
import { render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { callsTo, errorAnswer, onRoute } from "../common/lib/testHost";
import {
  FULL_ACCESS,
  jobStatus,
  missingPage,
  permissionDenial,
  SETUP_READY,
  setupFailing,
  setupIncomplete,
} from "../common/lib/testAnswers";
import { withQueryClient } from "@cove-extensions/ui-shared/testQueryClient";
import { type BulkJobStatus } from "../wire";
import { WORKING_IN_WHISPARR } from "../common/ui/copy";
import * as copy from "./missingCopy";
import {
  advance,
  CARD,
  fakeClock,
  MISSING,
  monitorTheSelection,
  NEIGHBOUR,
  OLDER,
  selectionBar,
  tabFilteredTo2024,
  tabOver,
  WHOLE_LIST,
} from "./testMissingTab";
import { WhisparrStudioMissingTab } from "./MissingTab";

vi.mock("@cove/runtime/components", () => import("./testCoveList"));

afterEach(() => window.history.replaceState({}, "", "/"));

test("a run that was not started says why in the selection bar, and above the cards once nothing is ticked", async () => {
  const user = userEvent.setup();
  tabOver(missingPage({ cards: [CARD], catalogueSize: 1, providerName: "a source" }));
  onRoute("POST", `${MISSING}/bulk-monitor`, errorAnswer(404));

  await monitorTheSelection(user);

  const reason = "Cove could not start the job. Try again.";
  const line = await within(selectionBar()).findByText(reason);
  // Beside the count, Cove leaves it one narrow column.
  expect(screen.getByText("1 selected").parentElement?.contains(line)).toBe(false);
  expect(screen.getAllByText(reason)).toHaveLength(1);

  await user.click(screen.getByRole("button", { name: "Deselect all" }));

  expect(screen.getByText(reason)).toBeDefined();
});

const AMBER = "var(--color-amber-400)";
/** The info mark takes the colour of the text. */
const NEUTRAL = "";

const markColor = (line: HTMLElement) =>
  line.closest("[role='status']")?.querySelector("svg")?.style.color;

test.each<[string, BulkJobStatus, string, string]>([
  [
    "left scenes unchanged",
    jobStatus("completed", {
      summary: "1 scene monitored, 2 refused by Whisparr.",
      entitiesRefused: 2,
    }),
    "1 scene monitored, 2 refused by Whisparr.",
    AMBER,
  ],
  [
    "failed before its first scene",
    jobStatus("failed", {
      error: "Nothing was changed. Whisparr is not connected.",
      summary: "Nothing was changed. Whisparr is not connected.",
    }),
    "Nothing was changed. Whisparr is not connected.",
    AMBER,
  ],
  [
    "failed with no summary",
    jobStatus("failed", { error: "Whisparr stopped answering." }),
    "Whisparr stopped answering.",
    AMBER,
  ],
  [
    "was cancelled",
    jobStatus("cancelled", { summary: "1 scene monitored, then cancelled." }),
    "1 scene monitored, then cancelled.",
    AMBER,
  ],
  ["was cancelled before it started", jobStatus("cancelled"), "The job was cancelled.", AMBER],
  [
    "skipped scenes",
    jobStatus("completed", {
      summary: "Nothing was unmonitored. Whisparr does not have the scene.",
      entitiesRefused: 0,
      entitiesPassedOver: 1,
    }),
    "Nothing was unmonitored. Whisparr does not have the scene.",
    NEUTRAL,
  ],
])(
  "a run that %s says so in the selection bar, which it keeps open",
  async (_named, ended, line, color) => {
    const user = userEvent.setup();
    tabOver(missingPage({ cards: [CARD], catalogueSize: 1 }));
    onRoute("POST", `${MISSING}/bulk-monitor`, { jobId: "job-1" });
    onRoute("GET", "job-status/job-1", ended);

    await monitorTheSelection(user);

    expect(markColor(await screen.findByText(line))).toBe(color);
    // The list is read again after the run, and the bar outlasts that.
    await waitFor(() => expect(callsTo("GET", MISSING)).toHaveLength(2));
    await user.click(within(selectionBar()).getByRole("button", { name: "Monitor" }));
    expect(within(selectionBar()).getByText(line)).toBeDefined();
    expect(screen.getAllByText(line)).toHaveLength(1);
  },
);

test("a search of every ticked scene says that it started, and keeps the ticks", async () => {
  const user = userEvent.setup();
  tabOver(missingPage({ cards: [CARD], catalogueSize: 1 }));
  onRoute("POST", `${MISSING}/bulk-monitor`, { jobId: "job-1" });
  onRoute(
    "GET",
    "job-status/job-1",
    jobStatus("completed", {
      summary: "Whisparr is searching for 1 scene.",
      entitiesApplied: 1,
      entitiesRefused: 0,
      entitiesPassedOver: 0,
    }),
  );

  await user.click(await screen.findByRole("button", { name: `Select ${CARD.title}` }));
  await user.click(within(selectionBar()).getByRole("button", { name: "Search" }));
  await user.click(within(screen.getByRole("dialog")).getByRole("button", { name: "Search" }));

  const line = await within(selectionBar()).findByText("Whisparr is searching for 1 scene.");
  expect(markColor(line)).toBe(NEUTRAL);
});

test("a search held back by a pause says so in the selection bar until the next press, and sends nothing", async () => {
  const user = userEvent.setup();
  const paused = { ...SETUP_READY, downloadsPaused: true };
  tabOver(missingPage({ cards: [CARD], catalogueSize: 1 }), "/studios/7", paused);
  onRoute("GET", "setup", paused);
  onRoute("POST", `${MISSING}/bulk-monitor`, { jobId: "job-1" });
  onRoute("GET", "job-status/job-1", jobStatus("running"));

  await user.click(await screen.findByRole("button", { name: `Select ${CARD.title}` }));
  await user.click(within(selectionBar()).getByRole("button", { name: "Search" }));

  const line = await within(selectionBar()).findByText(/^Nothing was searched/);
  expect(line.textContent).toBe(
    "Nothing was searched, because downloads are paused. Resume them in Settings → Extensions → Whisparr Sync.",
  );
  expect(markColor(line)).toBe(AMBER);
  expect(callsTo("POST", `${MISSING}/bulk-monitor`)).toEqual([]);

  await user.click(within(selectionBar()).getByRole("button", { name: "Unmonitor" }));

  await waitFor(() => expect(screen.queryByText(/^Nothing was searched/)).toBeNull());
  expect(callsTo("POST", `${MISSING}/bulk-monitor`)).toHaveLength(1);
});

test("a search held back by a pause names no way to resume to an account that cannot do it", async () => {
  const user = userEvent.setup();
  const paused = { ...SETUP_READY, downloadsPaused: true };
  tabOver(missingPage({ cards: [CARD], catalogueSize: 1 }), "/studios/7", paused, {
    ...FULL_ACCESS,
    canConfigure: false,
  });
  onRoute("GET", "setup", paused);

  await user.click(await screen.findByRole("button", { name: `Select ${CARD.title}` }));
  await user.click(within(selectionBar()).getByRole("button", { name: "Search" }));

  expect((await within(selectionBar()).findByText(/^Nothing was searched/)).textContent).toBe(
    "Nothing was searched, because downloads are paused. Someone who can change the Whisparr Sync settings can resume them.",
  );
});

test("the Search after one that a pause held back asks its question once the pause is over", async () => {
  const user = userEvent.setup();
  const paused = { ...SETUP_READY, downloadsPaused: true };
  tabOver(missingPage({ cards: [CARD], catalogueSize: 1 }), "/studios/7", paused);
  onRoute("GET", "setup", SETUP_READY);
  await user.click(await screen.findByRole("button", { name: `Select ${CARD.title}` }));
  await user.click(within(selectionBar()).getByRole("button", { name: "Search" }));
  await within(selectionBar()).findByText(/^Nothing was searched/);

  await user.click(within(selectionBar()).getByRole("button", { name: "Search" }));

  await screen.findByRole("dialog", { name: "Search" });
  expect(screen.queryByText(/^Nothing was searched/)).toBeNull();
});

test("a job whose status could not be followed keeps the ticks and says so", async () => {
  fakeClock();
  const user = userEvent.setup();
  tabOver(missingPage({ cards: [CARD], catalogueSize: 1 }));
  onRoute("POST", `${MISSING}/bulk-monitor`, { jobId: "job-1" });
  onRoute("GET", "job-status/job-1", () => Promise.reject(new Error("nothing answered")));

  await monitorTheSelection(user);

  // Past the last read that the follow sends before it gives up.
  await advance(15_000);

  await waitFor(() =>
    expect(selectionBar().textContent).toContain(
      "Cove could not read the job's result. Check Settings → Operations → Jobs.",
    ),
  );
});

test("a run over a filtered list marks no card once the filter is cleared", async () => {
  const user = userEvent.setup();
  tabFilteredTo2024(() => WHOLE_LIST);
  onRoute("POST", `${MISSING}/monitor-all`, { jobId: "job-1" });
  onRoute("GET", "job-status/job-1", jobStatus("running"));
  await screen.findByText(CARD.title);

  await user.click(screen.getByRole("button", { name: copy.MISSING_MONITOR_ALL }));
  await user.click(
    within(screen.getByRole("dialog")).getByRole("button", { name: copy.MISSING_MONITOR_ALL }),
  );
  expect(await screen.findByText(WORKING_IN_WHISPARR)).toBeDefined();

  await user.click(screen.getByRole("button", { name: "Remove filter: Year" }));

  expect(await screen.findByText(OLDER.title)).toBeDefined();
  expect(screen.queryByText(WORKING_IN_WHISPARR)).toBeNull();
});

test("a run that changed every ticked scene clears the ticks once it ends", async () => {
  const user = userEvent.setup();
  tabOver(missingPage({ cards: [CARD], catalogueSize: 1 }));
  onRoute("POST", `${MISSING}/bulk-monitor`, { jobId: "job-1" });
  const ended = Promise.withResolvers<BulkJobStatus>();
  onRoute("GET", "job-status/job-1", () => ended.promise);

  await monitorTheSelection(user);
  expect(within(selectionBar()).getByText("1 selected")).toBeDefined();

  ended.resolve(jobStatus("completed", { entitiesApplied: 1 }));

  await waitFor(() =>
    expect(screen.queryByRole("group", { name: "Selection actions" })).toBeNull(),
  );
});

test("the selection sends exactly the ticked scenes and the verb that was pressed", async () => {
  const user = userEvent.setup();
  tabOver(missingPage({ cards: [CARD, NEIGHBOUR, OLDER], catalogueSize: 3 }));
  onRoute("POST", `${MISSING}/bulk-monitor`, { jobId: "job-1" });
  onRoute("GET", "job-status/job-1", jobStatus("running"));

  await user.click(await screen.findByRole("button", { name: `Select ${CARD.title}` }));
  await user.click(screen.getByRole("button", { name: `Select ${OLDER.title}` }));
  await user.click(within(selectionBar()).getByRole("button", { name: "Unmonitor" }));

  await waitFor(() =>
    expect(callsTo("POST", `${MISSING}/bulk-monitor`).map((call) => call.body)).toEqual([
      { providerSceneIds: [CARD.providerSceneId, OLDER.providerSceneId], verb: "unmonitor" },
    ]),
  );
});

test.each<[string, "monitor-all" | "unmonitor-all"]>([
  [copy.MISSING_MONITOR_ALL, "monitor-all"],
  [copy.MISSING_UNMONITOR_ALL, "unmonitor-all"],
])("%s sends the filters in force and no scene", async (control, route) => {
  const user = userEvent.setup();
  tabFilteredTo2024(() => WHOLE_LIST);
  onRoute("POST", `${MISSING}/${route}`, { jobId: "job-1" });
  onRoute("GET", "job-status/job-1", jobStatus("running"));
  await screen.findByText(CARD.title);

  await user.click(screen.getByRole("button", { name: control }));
  await user.click(within(screen.getByRole("dialog")).getByRole("button", { name: control }));

  await waitFor(() =>
    expect(
      callsTo("POST", `${MISSING}/${route}`).map(({ query, body }) => [query.toString(), body]),
    ).toEqual([["filters=year%3A2024", undefined]]),
  );
});

// The follow of a run outlasts the tab that started it, so another test's job is still read here.
test("a run that ends after its tab closed has the list read again on the next visit", async () => {
  const user = userEvent.setup();
  const { client, unmount } = tabOver(missingPage({ cards: [CARD], catalogueSize: 1 }));
  onRoute("POST", `${MISSING}/bulk-monitor`, { jobId: "job-of-a-closed-tab" });
  const ended = Promise.withResolvers<BulkJobStatus>();
  onRoute("GET", "job-status/job-of-a-closed-tab", () => ended.promise);
  await monitorTheSelection(user);
  await waitFor(() => expect(callsTo("GET", "job-status/job-of-a-closed-tab")).toHaveLength(1));

  unmount();
  ended.resolve(jobStatus("completed", { entitiesApplied: 1 }));
  onRoute("GET", MISSING, missingPage({ cards: [NEIGHBOUR], catalogueSize: 1 }));
  await waitFor(() => expect(client.isFetching()).toBe(0));
  render(withQueryClient(<WhisparrStudioMissingTab entityId={7} />, client));

  expect(await screen.findByText(NEIGHBOUR.title)).toBeDefined();
});

test("a tab opened again marks the scenes its job still covers, and then says what the job left", async () => {
  const user = userEvent.setup();
  const { client, unmount } = tabOver(missingPage({ cards: [CARD, OLDER], catalogueSize: 2 }));
  onRoute("POST", `${MISSING}/bulk-monitor`, { jobId: "job-of-a-tab-left" });
  onRoute("GET", "job-status/job-of-a-tab-left", jobStatus("running"));
  await monitorTheSelection(user);
  await screen.findByText(WORKING_IN_WHISPARR);

  unmount();
  render(withQueryClient(<WhisparrStudioMissingTab entityId={7} />, client));
  expect(screen.getAllByText(WORKING_IN_WHISPARR)).toHaveLength(1);
  const left = "0 scenes monitored, 1 refused by Whisparr.";
  onRoute(
    "GET",
    "job-status/job-of-a-tab-left",
    jobStatus("completed", { summary: left, entitiesRefused: 1 }),
  );

  expect(await screen.findByText(left, {}, { timeout: 3000 })).toBeDefined();
  expect(screen.queryByText(WORKING_IN_WHISPARR)).toBeNull();
});

test.each([
  [
    "whose start got no answer",
    errorAnswer(500),
    "Cove could not confirm that the job started. Check Settings → Operations → Jobs.",
  ],
  [
    "the account may not start",
    errorAnswer(403, permissionDenial("com.alextomas955.whisparrsync.use")),
    "Your Cove account cannot change Whisparr. It needs permission to use Whisparr Sync.",
  ],
])("a run %s says so in the selection bar", async (_named, answer, sentence) => {
  tabOver(missingPage({ cards: [CARD], catalogueSize: 1 }));
  onRoute("POST", `${MISSING}/bulk-monitor`, answer);

  await monitorTheSelection(userEvent.setup());

  const line = await within(selectionBar()).findByText(
    sentence.slice(0, sentence.indexOf(".") + 1),
    {
      exact: false,
    },
  );
  expect(line.textContent).toBe(sentence);
  expect(markColor(line)).toBe(AMBER);
});

// The setup was ready when the tab read it, and a check failed before the press reached the server.
test("a run refused for the setup reads it again, and the tab names the failed check", async () => {
  tabOver(missingPage({ cards: [CARD], catalogueSize: 1 }));
  onRoute("GET", "setup", setupFailing({ kind: "renaming", reason: "renameFoldersOn" }));
  onRoute("POST", `${MISSING}/bulk-monitor`, errorAnswer(409, setupIncomplete("File renaming")));

  await monitorTheSelection(userEvent.setup());

  expect((await screen.findByRole("note")).textContent).toContain("File renaming check failed");
});
