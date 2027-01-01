// @vitest-environment jsdom
import { beforeEach, describe, expect, test, vi } from "vitest";
import { createElement } from "react";
import type { QueryClient } from "@tanstack/react-query";
import { act, render, renderHook, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { callsTo, errorAnswer, hostCalls, onRoute } from "../../common/lib/testHost";
import { withQueryClient } from "@cove-extensions/ui-shared/testQueryClient";
import {
  callbackView,
  jobStatus,
  NOTHING_COUNTED,
  permissionDenial,
  setupFailing,
  setupIncomplete,
} from "../../common/lib/testAnswers";
import { answerSettingsPage, createSetupQueryClient } from "../../common/lib/testSetup";

import {
  whisparrSyncGetSyncPreviewQueryKey,
  type DeletedFileBehavior,
  type SetupCheckView,
  type SyncPreviewRead,
  type SyncPreviewView,
  type SyncProgress,
} from "../../wire";
import type { EndedRun } from "../../common/lib/run";
import { SETUP_COULD_NOT_BE_READ, unavailableUntilCheckPasses } from "../setup/setupCopy";
import { minutesAgo } from "../settingsCopy";
import {
  SYNC_ALREADY_IN_WHISPARR,
  SYNC_ALSO_MONITOR,
  SYNC_IS_RUNNING,
  SYNC_IS_STARTING,
  SYNC_LIBRARY,
  SYNC_MONITORED_MAY_UPGRADE,
  SYNC_NOTHING_IDENTIFIED,
  SYNC_ONLY_CHECKS_DELETED_FILES,
  SYNC_COUNT,
  SYNC_COUNT_AGAIN,
  SYNC_COUNT_DID_NOT_FINISH,
  SYNC_IS_COUNTING,
  SYNC_LAST_DID_NOT_FINISH,
  SYNC_NOT_YET_IN_WHISPARR,
  SYNC_RECOUNT_DID_NOT_FINISH,
  SYNC_REGISTERS_THE_SCENES_YOU_OWN,
} from "./syncCopy";
import type { AsyncRegionState } from "../../common/ui/asyncRead";
import { SyncLibrarySection } from "./SyncLibrarySection";
import { WhisparrSyncPage } from "../WhisparrSyncPage";
import { syncConfirmation } from "./syncLibrary";
import { useSyncLibrary, type UseSyncLibrary } from "./useSyncLibrary";

const NOW = Date.parse("2026-09-10T12:00:00Z");

const PREVIEW = "sync/preview";
const RUN = "sync/run";
const POLL_MS = 1500;

beforeEach(() => answerSettingsPage());

const COUNTS: SyncPreviewView = {
  notYetThere: 5898,
  alreadyThere: 0,
  skipped: 1648,
  withNoFileRecorded: 0,
  countedAt: new Date(NOW - 30 * 60_000).toISOString(),
  source: "stashDb",
  endpoint: "https://stashdb.org/graphql",
};

const SKIPPED_LABEL = "Skipped, no StashDB ID";
const SKIPPED_REASON =
  "Whisparr finds scenes only by StashDB ID. Add StashDB IDs to these videos in the Tagger view of Videos. Then select Count again.";

const HELD_COUNTS: SyncPreviewRead = { ...NOTHING_COUNTED, view: COUNTS };

const STARTING: UseSyncLibrary["press"] = {
  kind: "inFlight",
  sent: { body: { alsoMonitor: false } },
};

function section({
  setupReason = null,
  deletedFileBehavior = "unmonitor",
  ...overrides
}: Partial<UseSyncLibrary> & {
  setupReason?: string | null;
  deletedFileBehavior?: DeletedFileBehavior;
}) {
  return createElement(SyncLibrarySection, {
    sync: {
      lastSyncedAt: null,
      lastSyncUnfinished: false,
      counts: null,
      preview: { status: "empty", outage: false },
      counting: false,
      progress: null,
      count: () => undefined,
      countMetASync: false,
      ownCountStopped: false,
      recountFailed: false,
      syncRunning: false,
      run: null,
      monitorAlso: false,
      chooseMonitorAlso: () => undefined,
      press: { kind: "atRest" },
      sync: () => undefined,
      ...overrides,
    },
    now: NOW,
    deletedFileBehavior,
    setupReason,
    connectionReason: null,
  });
}

async function renderPage(setup?: SetupCheckView): Promise<QueryClient> {
  onRoute("GET", "callback/status", callbackView({ status: "notRegistered" }));
  // The page asks again when it opens.
  if (setup !== undefined) onRoute("GET", "setup", setup);
  const client = createSetupQueryClient(setup);
  render(withQueryClient(createElement(WhisparrSyncPage), client));
  await waitFor(() => {
    expect(callsTo("GET", PREVIEW)).toHaveLength(1);
    expect(client.isFetching(), "the page's reads never answered").toBe(0);
  });
  return client;
}

// The real clock keeps running, so a scripted reply still settles while the poll's timer is faked.
function fakeClock(): ReturnType<typeof userEvent.setup> {
  vi.useFakeTimers({ shouldAdvanceTime: true });
  return userEvent.setup({ advanceTimers: (ms) => vi.advanceTimersByTime(ms) });
}

async function advance(ms: number): Promise<void> {
  await act(() => vi.advanceTimersByTimeAsync(ms));
}

function startsWith(prefix: string): (name: string) => boolean {
  return (name) => name.startsWith(prefix);
}

function countButton(): HTMLButtonElement {
  return screen.getByRole<HTMLButtonElement>("button", {
    name: (name) => name.startsWith(SYNC_COUNT) || name.startsWith(SYNC_COUNT_AGAIN),
  });
}

function syncButton(): HTMLButtonElement {
  return screen.getByRole<HTMLButtonElement>("button", { name: startsWith(SYNC_LIBRARY) });
}

function statusLines(): string[] {
  return within(screen.getByRole("region", { name: "Library sync" }))
    .getAllByRole("status")
    .map((line) => line.textContent)
    .filter((text) => text !== "");
}

function isRunning(): boolean {
  return statusLines().includes(SYNC_IS_RUNNING);
}

const markColor = (line: HTMLElement) =>
  line.closest("[role='status']")?.querySelector("svg")?.style.color;

function spinners(): Element[] {
  return [...document.body.querySelectorAll("svg.animate-spin")];
}

function figures(): Record<string, string> {
  return Object.fromEntries(
    [SYNC_NOT_YET_IN_WHISPARR, SYNC_ALREADY_IN_WHISPARR, SKIPPED_LABEL].flatMap((label) => {
      const shown = screen.queryByText(label);
      return shown === null ? [] : [[label, shown.previousElementSibling?.textContent ?? ""]];
    }),
  );
}

const HELD_FIGURES = {
  [SYNC_NOT_YET_IN_WHISPARR]: "5,898",
  [SYNC_ALREADY_IN_WHISPARR]: "0",
  [SKIPPED_LABEL]: "1,648",
};

function isPrimary(button: HTMLElement): boolean {
  return button.classList.contains("bg-accent");
}

describe("the preview's four slots", () => {
  test("before any count the count is the only control, and the main one until a sync has run", () => {
    const { unmount } = render(section({ lastSyncedAt: null }));

    expect(screen.getAllByRole("button")).toEqual([countButton()]);
    expect(isPrimary(countButton())).toBe(true);
    // Three zeros would read as a report that nothing would sync.
    expect(figures()).toEqual({});
    unmount();

    render(section({ lastSyncedAt: new Date(NOW - 3 * 60 * 60_000).toISOString() }));

    expect(isPrimary(countButton())).toBe(false);
    expect(screen.getByText("Last sync: 3 hours ago.")).toBeDefined();
  });

  test("after a sync that did not finish the card says so in place of the age, also beside a count", async () => {
    const { unmount } = render(
      section({ counts: COUNTS, preview: CONTENT, lastSyncUnfinished: true }),
    );

    expect(screen.getByText(SYNC_LAST_DID_NOT_FINISH)).toBeDefined();
    expect(screen.queryByText(/^Last count:/)).toBeNull();
    unmount();

    onRoute("GET", PREVIEW, {
      ...NOTHING_COUNTED,
      lastSyncedAt: "2026-12-01T09:00:00Z",
      lastSyncUnfinished: true,
    });
    await renderPage();

    expect(screen.getByText("The last sync did not finish. Run it again.")).toBeDefined();
    expect(screen.queryByText(/^Last sync:/)).toBeNull();
  });

  test("while the count runs a spinner and the counting sentence render, and the region is busy", () => {
    const { container } = render(
      section({ preview: { status: "reading", outage: false }, counting: true }),
    );

    expect(screen.getByText(SYNC_IS_COUNTING)).toBeDefined();
    expect(spinners().length).toBeGreaterThan(0);
    expect(container.querySelector('[aria-busy="true"]')).not.toBeNull();
    expect(figures()).toEqual({});
  });

  test("a finished count renders its figures, its age, what a sync adds and what the skipped row means", () => {
    render(section({ counts: COUNTS, preview: { status: "content", outage: false } }));

    expect(screen.getByText(SYNC_REGISTERS_THE_SCENES_YOU_OWN)).toBeDefined();
    expect(figures()).toEqual(HELD_FIGURES);
    expect(screen.getByText(`Last count: ${minutesAgo(30)}.`, { exact: false })).toBeDefined();
    expect(screen.getByText(SKIPPED_REASON, { exact: false })).toBeDefined();
  });

  test("with nothing skipped only the count's age is stated", () => {
    render(section({ counts: { ...COUNTS, skipped: 0 }, preview: CONTENT }));

    expect(screen.getByText(`Last count: ${minutesAgo(30)}.`)).toBeDefined();
    expect(screen.queryByText(SKIPPED_REASON, { exact: false })).toBeNull();
  });

  test("what Whisparr holds with no file is stated under what it holds", () => {
    render(
      section({
        counts: { ...COUNTS, alreadyThere: 40, withNoFileRecorded: 12 },
        preview: CONTENT,
      }),
    );

    expect(screen.getByText("12 with no file recorded")).toBeDefined();
  });

  test("a failed recount over held counts states the failure above them", () => {
    render(section({ counts: COUNTS, preview: { status: "content", outage: true } }));

    expect(screen.getByText(SYNC_COUNT_DID_NOT_FINISH)).toBeDefined();
    expect(figures()).toEqual(HELD_FIGURES);
  });

  test("while a run is in flight the card says so and offers nothing to press", () => {
    render(section({ counts: COUNTS, preview: CONTENT, syncRunning: true }));

    expect(isRunning()).toBe(true);
    expect(screen.queryByRole("button")).toBeNull();
    expect(screen.queryByRole("switch")).toBeNull();
    expect(figures()).toEqual({});
  });
});

const HALF_SYNCED: SyncProgress = {
  scenesDone: 2894,
  scenesTotal: 5788,
  scenesFailed: 0,
  scenesPerStep: 1,
  secondsLeft: 5 * 60 * 60,
};

const HALF_COUNTED: SyncProgress = {
  ...HALF_SYNCED,
  scenesDone: 3000,
  scenesTotal: 6044,
  scenesPerStep: 1000,
  secondsLeft: null,
};

describe("how far a sync or a count is", () => {
  test("a sync shows its scenes, a bar, the time left, and that the page can be left", () => {
    render(section({ syncRunning: true, progress: HALF_SYNCED }));

    const bar = screen.getByRole("progressbar", { name: "Library sync progress" });
    expect(bar.getAttribute("aria-valuenow")).toBe("50");
    expect(bar.getAttribute("aria-valuetext")).toBe("2,894 of 5,788 scenes done");
    expect(screen.getByText("50%")).toBeDefined();
    expect(screen.getByText("About 5 hours left.")).toBeDefined();
    expect(screen.queryByText(/failed so far/)).toBeNull();
    expect(screen.getByText("This job is also in Settings → Operations → Jobs.")).toBeDefined();
    // Announced each time it changed, the progress would interrupt a screen reader for hours.
    expect(statusLines()).toEqual([SYNC_IS_RUNNING]);
  });

  test.each([
    [20, "About 1 minute left."],
    [59.8 * 60, "About 1 hour left."],
    [47 * 60 * 60, "About 47 hours left."],
    [60 * 60 * 60, "About 3 days left."],
    [null, "Cove cannot estimate the time left yet."],
  ])("with %s seconds left it says %s", (secondsLeft, sentence) => {
    render(section({ syncRunning: true, progress: { ...HALF_SYNCED, secondsLeft } }));

    expect(screen.getByText(sentence)).toBeDefined();
  });

  test("a sync says how many scenes failed so far", () => {
    render(section({ syncRunning: true, progress: { ...HALF_SYNCED, scenesFailed: 1 } }));

    expect(screen.getByText("1 scene failed so far. Cove continues with the rest.")).toBeDefined();
  });

  test("a sync that has done every scene says what it still does, and what failed", () => {
    render(
      section({
        syncRunning: true,
        progress: { ...HALF_SYNCED, scenesDone: 5788, scenesFailed: 3 },
      }),
    );

    expect(screen.getByText("100%")).toBeDefined();
    expect(screen.queryByText(/ left\.$/)).toBeNull();
    expect(
      screen.getByText("Cove is checking for deleted or replaced files and counting again."),
    ).toBeDefined();
    expect(screen.getByText("3 scenes failed.")).toBeDefined();
  });

  test("a sync whose scenes are not known yet shows no bar", () => {
    render(section({ syncRunning: true }));

    expect(isRunning()).toBe(true);
    expect(screen.queryByRole("progressbar")).toBeNull();
  });

  test("a count shows its scenes, a bar and by how much it moves", () => {
    render(section({ counting: true, progress: HALF_COUNTED }));

    const bar = screen.getByRole("progressbar", { name: "Count progress" });
    expect(bar.getAttribute("aria-valuetext")).toBe("3,000 of 6,044 scenes counted");
    expect(screen.getByText("49%")).toBeDefined();
    expect(screen.getByText("The count moves in steps of 1,000 scenes.")).toBeDefined();
    expect(statusLines()).toEqual([SYNC_IS_COUNTING]);
  });

  test("a count that takes one step says that it is short, and shows no bar", () => {
    render(
      section({ counting: true, progress: { ...HALF_COUNTED, scenesDone: 0, scenesTotal: 640 } }),
    );

    expect(screen.getByText("640 scenes. This takes a few seconds.")).toBeDefined();
    expect(screen.queryByRole("progressbar")).toBeNull();
  });

  test("the page reads the progress while a count runs, and drops it when the count ends", async () => {
    const user = fakeClock();
    onRoute("GET", PREVIEW, NOTHING_COUNTED);
    await renderPage();
    onRoute("POST", PREVIEW, { jobId: "job-4", refusal: "none" });
    onRoute("GET", "/api/jobs/job-4", jobStatus("running"));
    onRoute("GET", PREVIEW, { ...NOTHING_COUNTED, progress: HALF_COUNTED });
    await user.click(countButton());
    await advance(POLL_MS);
    expect(await screen.findByRole("progressbar", { name: "Count progress" })).toBeDefined();

    onRoute("GET", "/api/jobs/job-4", jobStatus("completed"));
    onRoute("GET", PREVIEW, HELD_COUNTS);
    await advance(POLL_MS);

    await waitFor(() => expect(figures()).toEqual(HELD_FIGURES));
    expect(screen.queryByRole("progressbar")).toBeNull();
  });
});

describe("a count this page did not start", () => {
  test("it is shown until it ends, and then its figures are", async () => {
    fakeClock();
    onRoute("GET", PREVIEW, { ...NOTHING_COUNTED, countRunning: true, progress: HALF_COUNTED });
    await renderPage();

    expect(screen.getByRole("progressbar", { name: "Count progress" })).toBeDefined();
    expect(statusLines()).toEqual([SYNC_IS_COUNTING]);

    onRoute("GET", PREVIEW, HELD_COUNTS);
    await advance(POLL_MS);

    await waitFor(() => expect(figures()).toEqual(HELD_FIGURES));
    expect(screen.queryByRole("progressbar")).toBeNull();
    const asked = callsTo("GET", PREVIEW).length;
    await advance(POLL_MS * 3);
    expect(callsTo("GET", PREVIEW)).toHaveLength(asked);
  });
});

describe("the count control", () => {
  test("it is named for a first press before a result and for a recount after one", () => {
    const { unmount } = render(section({ counts: null }));
    expect(countButton().textContent).toBe(SYNC_COUNT);
    unmount();

    render(section({ counts: COUNTS, preview: { status: "content", outage: false } }));
    expect(countButton().textContent).toContain(SYNC_COUNT_AGAIN);
  });

  test("while a count is in flight neither it nor the sync can be pressed, and each says why", () => {
    render(section({ counting: true, counts: COUNTS, preview: CONTENT }));

    for (const control of [countButton(), syncButton()]) {
      expect(control.getAttribute("aria-disabled")).toBe("true");
      expect(control.getAttribute("aria-label")).toContain(SYNC_IS_COUNTING);
    }
    expect(spinners()).toHaveLength(1);
  });

  test("after a failed count it is pressable again, and the failure is not on it", async () => {
    const pressed = vi.fn();
    render(section({ counts: null, preview: { status: "failed", outage: false }, count: pressed }));

    const control = countButton();
    expect(control.getAttribute("aria-disabled")).toBeNull();
    expect(control.textContent).not.toContain(SYNC_COUNT_DID_NOT_FINISH);

    await userEvent.click(control);
    expect(pressed).toHaveBeenCalledOnce();
  });
});

describe("the skipped figure", () => {
  test("links to Cove's videos with no Remote ID under the counted endpoint, in the Tagger view", () => {
    render(section({ counts: COUNTS, preview: CONTENT }));

    const link = screen.getByRole<HTMLAnchorElement>("link", {
      name: "Show these videos",
    });
    const target = new URL(link.getAttribute("href") ?? "", "https://cove.invalid");
    expect(target.pathname).toBe("/videos");
    expect(target.searchParams.get("view")).toBe("tagger");
    // The shape Cove's own Remote ID criterion writes into the address for "no Remote ID" under one
    // endpoint.
    expect(JSON.parse(target.searchParams.get("filters") ?? "null")).toEqual({
      remoteIdCriterion: { value: "https://stashdb.org/graphql", modifier: "EQUALS" },
      remoteIdValueCriterion: { value: "", modifier: "IS_NULL" },
    });
  });

  test("is plain text at zero, where there is nothing to list", () => {
    render(section({ counts: { ...COUNTS, skipped: 0 }, preview: CONTENT }));

    expect(figures()[SKIPPED_LABEL]).toBe("0");
    expect(screen.queryByRole("link")).toBeNull();
  });
});

describe("the section and the setup", () => {
  test("while a later setup step is outstanding the page offers the count, and the sync says which check it waits for", async () => {
    onRoute("GET", PREVIEW, HELD_COUNTS);
    await renderPage(setupFailing({ kind: "callback", reason: "notRegistered" }));

    expect(countButton().getAttribute("aria-disabled")).toBeNull();
    expect(screen.queryByRole("switch", { name: SYNC_ALSO_MONITOR })).toBeNull();
    expect(syncButton().getAttribute("aria-disabled")).toBe("true");
    expect(syncButton().getAttribute("aria-label")).toContain(
      unavailableUntilCheckPasses("callback"),
    );
  });

  test("while the setup could not be read the card says so, not that setup is unfinished", () => {
    render(section({ counts: COUNTS, preview: CONTENT, setupReason: SETUP_COULD_NOT_BE_READ }));

    expect(screen.getByText(SETUP_COULD_NOT_BE_READ)).toBeDefined();
    expect(syncButton().getAttribute("aria-label")).toContain(SETUP_COULD_NOT_BE_READ);
  });
});

describe("every way a count can fail leaves the same failed state", () => {
  test("nothing is counted on mount: the read starts no run", async () => {
    onRoute("GET", PREVIEW, NOTHING_COUNTED);
    await renderPage();

    expect(callsTo("GET", PREVIEW)).toHaveLength(1);
    expect(callsTo("POST", PREVIEW)).toEqual([]);
    expect(countButton().getAttribute("aria-disabled")).toBeNull();
  });

  test("a refused enqueue is a failed count", async () => {
    onRoute("GET", PREVIEW, NOTHING_COUNTED);
    await renderPage();

    onRoute("POST", PREVIEW, { jobId: null, refusal: "noInstanceConnected" });
    await userEvent.click(countButton());

    expect(await screen.findByText(SYNC_COUNT_DID_NOT_FINISH)).toBeDefined();
    expect(countButton().getAttribute("aria-disabled")).toBeNull();
  });

  test("a count refused because a sync runs shows the sync, and what came of the sync's own count", async () => {
    const user = fakeClock();
    onRoute("GET", PREVIEW, NOTHING_COUNTED);
    await renderPage();

    onRoute("POST", PREVIEW, { jobId: null, refusal: "alreadyRunning" });
    onRoute("GET", PREVIEW, { ...NOTHING_COUNTED, syncRunning: true });
    await user.click(countButton());

    await waitFor(() => expect(isRunning()).toBe(true));
    // The control that was pressed is gone, so the line that replaced it holds the focus.
    expect(document.activeElement?.textContent).toBe(SYNC_IS_RUNNING);

    onRoute("GET", PREVIEW, { ...NOTHING_COUNTED, recountFailed: true });
    await advance(4000);

    expect(await screen.findByText(SYNC_RECOUNT_DID_NOT_FINISH)).toBeDefined();
  });

  test("a sync that a later read finds takes no focus after a count that finished", async () => {
    onRoute("GET", PREVIEW, NOTHING_COUNTED);
    const client = await renderPage();
    onRoute("POST", PREVIEW, { jobId: "count-1", refusal: "none" });
    onRoute("GET", "/api/jobs/count-1", jobStatus("completed"));
    onRoute("GET", PREVIEW, HELD_COUNTS);
    await userEvent.click(countButton());
    await screen.findByText("5,898");
    act(() => countButton().blur());

    onRoute("GET", PREVIEW, { ...HELD_COUNTS, syncRunning: true });
    await act(() => client.invalidateQueries({ queryKey: whisparrSyncGetSyncPreviewQueryKey() }));

    await waitFor(() => expect(isRunning()).toBe(true));
    expect(document.activeElement).toBe(document.body);
  });

  // The counts are read again whenever the window regains focus, and on a save or a test of the
  // stored connection. Such a read answers no counts while Whisparr is down.
  test("a failed count stands when the counts are read again", async () => {
    onRoute("GET", PREVIEW, NOTHING_COUNTED);
    const client = await renderPage();

    onRoute("POST", PREVIEW, { jobId: null, refusal: "noInstanceConnected" });
    await userEvent.click(countButton());
    expect(await screen.findByText(SYNC_COUNT_DID_NOT_FINISH)).toBeDefined();

    // The second answer differs from the first only in a line the card draws, so its arrival shows.
    onRoute("GET", PREVIEW, {
      ...NOTHING_COUNTED,
      lastSyncedAt: new Date(Date.now() - 3.5 * 60 * 60_000).toISOString(),
    });
    await act(() => client.invalidateQueries({ queryKey: whisparrSyncGetSyncPreviewQueryKey() }));

    expect(await screen.findByText("Last sync: 3 hours ago.")).toBeDefined();
    expect(screen.getByText(SYNC_COUNT_DID_NOT_FINISH)).toBeDefined();
  });

  test("a count the last sync could not take says so, until a count from the page fails", async () => {
    onRoute("GET", PREVIEW, { ...NOTHING_COUNTED, recountFailed: true });
    await renderPage();

    expect(await screen.findByText(SYNC_RECOUNT_DID_NOT_FINISH)).toBeDefined();

    onRoute("POST", PREVIEW, { jobId: null, refusal: "noInstanceConnected" });
    await userEvent.click(countButton());

    expect(await screen.findByText(SYNC_COUNT_DID_NOT_FINISH)).toBeDefined();
    expect(screen.queryByText(SYNC_RECOUNT_DID_NOT_FINISH)).toBeNull();
  });

  test("a job that reports failed is a failed count", async () => {
    onRoute("GET", PREVIEW, NOTHING_COUNTED);
    await renderPage();

    onRoute("POST", PREVIEW, { jobId: "job-1", refusal: "none" });
    onRoute("GET", "/api/jobs/job-1", jobStatus("failed"));
    onRoute("GET", PREVIEW, { ...NOTHING_COUNTED, countFailed: true });
    await userEvent.click(countButton());

    expect(await screen.findByText(SYNC_COUNT_DID_NOT_FINISH)).toBeDefined();
    expect(countButton().getAttribute("aria-disabled")).toBeNull();
  });

  test("a count whose connection was removed while it ran is a failed count", async () => {
    onRoute("GET", PREVIEW, HELD_COUNTS);
    await renderPage();

    onRoute("POST", PREVIEW, { jobId: "job-1", refusal: "none" });
    onRoute("GET", "/api/jobs/job-1", jobStatus("failed"));
    onRoute("GET", PREVIEW, { ...NOTHING_COUNTED, refusal: "noInstanceConnected" });
    await userEvent.click(countButton());

    expect(await screen.findByText(SYNC_COUNT_DID_NOT_FINISH)).toBeDefined();
  });

  test("a failed count is stated above the counts before it on a page that did not start it", async () => {
    onRoute("GET", PREVIEW, { ...HELD_COUNTS, countFailed: true });
    await renderPage();

    expect(await screen.findByText(SYNC_COUNT_DID_NOT_FINISH)).toBeDefined();
    expect(figures()).toEqual(HELD_FIGURES);
  });

  test("a failed count of this page gives way to one that another page took since", async () => {
    onRoute("GET", PREVIEW, NOTHING_COUNTED);
    const client = await renderPage();
    onRoute("POST", PREVIEW, { jobId: "job-1", refusal: "none" });
    onRoute("GET", "/api/jobs/job-1", jobStatus("failed"));
    onRoute("GET", PREVIEW, { ...NOTHING_COUNTED, countFailed: true });
    await userEvent.click(countButton());
    expect(await screen.findByText(SYNC_COUNT_DID_NOT_FINISH)).toBeDefined();

    onRoute("GET", PREVIEW, HELD_COUNTS);
    await act(() => client.invalidateQueries({ queryKey: whisparrSyncGetSyncPreviewQueryKey() }));

    await waitFor(() => expect(figures()).toEqual(HELD_FIGURES));
    expect(screen.queryByText(SYNC_COUNT_DID_NOT_FINISH)).toBeNull();
  });

  test.each([
    ["the counts before it", HELD_COUNTS, HELD_FIGURES],
    ["no counts", NOTHING_COUNTED, {}],
  ])("a count that was cancelled leaves %s, and says nothing", async (_, before, shown) => {
    onRoute("GET", PREVIEW, before);
    await renderPage();
    onRoute("POST", PREVIEW, { jobId: "job-1", refusal: "none" });
    onRoute("GET", "/api/jobs/job-1", jobStatus("cancelled"));

    await userEvent.click(countButton());

    await waitFor(() => expect(callsTo("GET", PREVIEW).length).toBeGreaterThan(1));
    await waitFor(() => expect(countButton().getAttribute("aria-disabled")).toBeNull());
    expect(figures()).toEqual(shown);
    expect(screen.queryByText(SYNC_COUNT_DID_NOT_FINISH)).toBeNull();
    expect(statusLines()).toEqual([]);
  });

  test.each([
    ["finished", "completed", HELD_COUNTS],
    ["failed", "failed", { ...HELD_COUNTS, countFailed: true }],
  ] as const)(
    "a page whose count %s says that the count of a later sync did not finish",
    async (_, end, after) => {
      onRoute("GET", PREVIEW, HELD_COUNTS);
      const client = await renderPage();
      onRoute("POST", PREVIEW, { jobId: "job-1", refusal: "none" });
      onRoute("GET", "/api/jobs/job-1", jobStatus(end));
      onRoute("GET", PREVIEW, after);
      await userEvent.click(countButton());
      await waitFor(() => expect(callsTo("GET", PREVIEW).length).toBeGreaterThan(1));
      await waitFor(() => expect(countButton().getAttribute("aria-disabled")).toBeNull());

      onRoute("GET", PREVIEW, { ...NOTHING_COUNTED, recountFailed: true });
      await act(() => client.invalidateQueries({ queryKey: whisparrSyncGetSyncPreviewQueryKey() }));

      expect(await screen.findByText(SYNC_RECOUNT_DID_NOT_FINISH)).toBeDefined();
      expect(figures()).toEqual(HELD_FIGURES);
    },
  );

  test("a job the server can no longer find is a failed count", async () => {
    const user = fakeClock();
    onRoute("GET", PREVIEW, NOTHING_COUNTED);
    await renderPage();

    onRoute("POST", PREVIEW, { jobId: "job-2", refusal: "none" });
    onRoute("GET", "/api/jobs/job-2", errorAnswer(404));
    await user.click(countButton());

    expect(await screen.findByText(SYNC_COUNT_DID_NOT_FINISH)).toBeDefined();
    // Asked once: a missing job is not asked about again.
    await advance(5000);
    expect(callsTo("GET", "/api/jobs/job-2")).toHaveLength(1);
    expect(countButton().getAttribute("aria-disabled")).toBeNull();
  });

  test("a count of another account that Cove does not answer for is followed to its counts", async () => {
    const user = fakeClock();
    onRoute("GET", PREVIEW, NOTHING_COUNTED);
    await renderPage();

    onRoute("POST", PREVIEW, { jobId: "job-2", refusal: "none" });
    onRoute("GET", "/api/jobs/job-2", errorAnswer(404));
    onRoute("GET", PREVIEW, { ...NOTHING_COUNTED, countRunning: true });
    await user.click(countButton());

    expect(await screen.findByText(SYNC_IS_COUNTING)).toBeDefined();
    await advance(POLL_MS);
    expect(screen.queryByText(SYNC_COUNT_DID_NOT_FINISH)).toBeNull();

    onRoute("GET", PREVIEW, HELD_COUNTS);
    await advance(POLL_MS);

    await waitFor(() => expect(figures()).toEqual(HELD_FIGURES));
    expect(screen.queryByText(SYNC_COUNT_DID_NOT_FINISH)).toBeNull();
  });

  test("a completed job's counts reach the region as content and are announced, and the poll stops", async () => {
    const user = fakeClock();
    onRoute("GET", PREVIEW, NOTHING_COUNTED);
    await renderPage();

    onRoute("POST", PREVIEW, { jobId: "job-3", refusal: "none" });
    onRoute("GET", "/api/jobs/job-3", jobStatus("running"));
    await user.click(countButton());

    expect(await screen.findByText(SYNC_IS_COUNTING)).toBeDefined();
    await waitFor(() => expect(callsTo("GET", "/api/jobs/job-3")).toHaveLength(1));

    onRoute("GET", "/api/jobs/job-3", jobStatus("completed"));
    onRoute("GET", PREVIEW, HELD_COUNTS);
    await advance(POLL_MS);

    expect(await screen.findByText(SYNC_NOT_YET_IN_WHISPARR)).toBeDefined();
    expect(figures()).toEqual(HELD_FIGURES);
    expect(screen.getAllByRole("status").map((region) => region.textContent)).toContain(
      "Count finished: 5,898 not yet in Whisparr, 0 already in Whisparr, 1,648 skipped with no StashDB ID.",
    );
    expect(screen.queryByText(SYNC_IS_COUNTING)).toBeNull();
    expect(countButton().getAttribute("aria-disabled")).toBeNull();

    const asked = hostCalls.length;
    await advance(5000);
    expect(hostCalls.length).toBe(asked);
  });
});

const CONTENT: AsyncRegionState = { status: "content", outage: false };

const EVERY_SYNC_REASON = [SYNC_IS_STARTING, SYNC_IS_COUNTING, SYNC_NOTHING_IDENTIFIED];

function reasonsStated(): string[] {
  const name = syncButton().getAttribute("aria-label") ?? "";
  return EVERY_SYNC_REASON.filter((reason) => name.includes(reason));
}

function confirmDialog(): HTMLElement {
  return screen.getByRole("dialog", { name: SYNC_LIBRARY });
}

describe("the monitor choice", () => {
  test("flipping it reports the new state and issues no request", async () => {
    const chosen = vi.fn();
    render(section({ counts: COUNTS, preview: CONTENT, chooseMonitorAlso: chosen }));

    await userEvent.click(screen.getByRole("switch", { name: SYNC_ALSO_MONITOR }));

    expect(chosen).toHaveBeenCalledExactlyOnceWith(true);
    expect(hostCalls).toEqual([]);
  });

  test("it names itself and states what monitoring does not do by itself", () => {
    render(section({ counts: COUNTS, preview: CONTENT }));

    const choice = screen.getByRole<HTMLButtonElement>("switch", { name: SYNC_ALSO_MONITOR });
    expect(choice.disabled).toBe(false);
    expect(choice.getAttribute("aria-checked")).toBe("false");
    expect(screen.getByText(SYNC_MONITORED_MAY_UPGRADE)).toBeDefined();
  });

  test("while the run starts neither it nor the sync can be pressed, and each says why", async () => {
    const chosen = vi.fn();
    render(
      section({ counts: COUNTS, preview: CONTENT, press: STARTING, chooseMonitorAlso: chosen }),
    );

    const choice = screen.getByRole<HTMLButtonElement>("switch", {
      name: (name) => name.startsWith(SYNC_ALSO_MONITOR) && name.endsWith(SYNC_IS_STARTING),
    });
    expect(choice.disabled).toBe(true);
    expect(syncButton().getAttribute("aria-disabled")).toBe("true");
    expect(syncButton().getAttribute("aria-label")).toContain(SYNC_IS_STARTING);

    await userEvent.click(choice);
    expect(chosen).not.toHaveBeenCalled();
  });

  test("a count that identified no scene offers no monitor choice, and says there is nothing", () => {
    render(
      section({
        counts: { ...COUNTS, notYetThere: 0, alreadyThere: 0 },
        preview: CONTENT,
        monitorAlso: true,
      }),
    );

    expect(screen.queryByRole("switch", { name: SYNC_ALSO_MONITOR })).toBeNull();
    expect(reasonsStated()).toEqual([SYNC_NOTHING_IDENTIFIED]);
    expect(syncButton().getAttribute("aria-disabled")).toBe("true");
  });
});

describe("the confirmation in front of the run", () => {
  test.each([false, true])(
    "pressing sync opens it, states what the run does with monitoring %s, and enqueues nothing yet",
    async (monitorAlso) => {
      const started = vi.fn();
      render(section({ counts: COUNTS, preview: CONTENT, monitorAlso, sync: started }));

      await userEvent.click(syncButton());

      const opened = confirmDialog();
      expect(opened.textContent).toContain(syncConfirmation(COUNTS, monitorAlso, "unmonitor"));
      expect(within(opened).getByRole("button", { name: SYNC_LIBRARY })).toBeDefined();

      expect(hostCalls).toEqual([]);
      expect(within(opened).queryByRole("status")).toBeNull();
      expect(started).not.toHaveBeenCalled();
    },
  );

  test("with nothing left to add it can still be pressed, and says that it checks for deleted or replaced files", async () => {
    const started = vi.fn();
    const inSync = {
      counts: { ...COUNTS, notYetThere: 0, alreadyThere: 4444 },
      preview: CONTENT,
      deletedFileBehavior: "exclude" as const,
      sync: started,
    };
    const { rerender } = render(section({ ...inSync, monitorAlso: true }));
    expect(screen.queryByText(SYNC_ONLY_CHECKS_DELETED_FILES)).toBeNull();
    rerender(section(inSync));
    expect(
      screen.getByText("Nothing to add. The sync only checks for deleted or replaced files."),
    ).toBeDefined();

    await userEvent.click(syncButton());
    const opened = confirmDialog();
    expect(opened.textContent).toContain(
      "and Whisparr excludes the scenes whose files you deleted.",
    );
    await userEvent.click(within(opened).getByRole("button", { name: SYNC_LIBRARY }));

    expect(started).toHaveBeenCalledOnce();
  });

  test("cancelling closes it and changes nothing", async () => {
    const started = vi.fn();
    render(section({ counts: COUNTS, preview: CONTENT, sync: started }));

    await userEvent.click(syncButton());
    await userEvent.click(within(confirmDialog()).getByRole("button", { name: "Cancel" }));

    expect(screen.queryByRole("dialog")).toBeNull();
    expect(started).not.toHaveBeenCalled();
  });

  test("confirming closes it and starts the run once", async () => {
    const started = vi.fn();
    render(section({ counts: COUNTS, preview: CONTENT, sync: started }));

    await userEvent.click(syncButton());
    await userEvent.click(within(confirmDialog()).getByRole("button", { name: SYNC_LIBRARY }));

    expect(screen.queryByRole("dialog")).toBeNull();
    expect(started).toHaveBeenCalledOnce();
  });
});

test("a sync of another account that Cove does not answer for is shown as running, with no result", async () => {
  onRoute("GET", PREVIEW, { ...HELD_COUNTS, syncRunning: true });
  onRoute("POST", RUN, { jobId: "run-3", refusal: "alreadyRunning" });
  const answered = Promise.withResolvers<ReturnType<typeof errorAnswer>>();
  onRoute("GET", "/api/jobs/run-3", () => answered.promise);
  const hook = renderHook(() => useSyncLibrary(), {
    wrapper: ({ children }) => withQueryClient(children),
  });
  act(() => hook.result.current.sync());
  await waitFor(() => expect(hook.result.current.run?.kind).toBe("underWay"));
  answered.resolve(errorAnswer(404));
  await waitFor(() => expect(hook.result.current.run).toBeNull());
  expect(hook.result.current.syncRunning).toBe(true);
});

describe("the run the section enqueues", () => {
  async function confirmSync(user: ReturnType<typeof userEvent.setup>): Promise<void> {
    await user.click(await screen.findByRole("button", { name: startsWith(SYNC_LIBRARY) }));
    await user.click(within(confirmDialog()).getByRole("button", { name: SYNC_LIBRARY }));
  }

  test("a start while a sync started elsewhere runs says that the sync runs", async () => {
    onRoute("GET", PREVIEW, HELD_COUNTS);
    await renderPage();

    onRoute("POST", RUN, { jobId: "run-5", refusal: "alreadyRunning" });
    onRoute("GET", "/api/jobs/run-5", jobStatus("running"));
    await confirmSync(userEvent.setup());

    await waitFor(() => expect(isRunning()).toBe(true));
  });

  test.each([
    [
      "that got no answer",
      errorAnswer(500),
      "Cove could not confirm that the job started. Check Settings → Operations → Jobs.",
    ],
    [
      "the account may not make",
      errorAnswer(403, permissionDenial("extensions.configure")),
      "Your Cove account cannot do this. It needs permission to configure extensions.",
    ],
    [
      "refused for the setup",
      errorAnswer(409, setupIncomplete("File renaming")),
      "Nothing was changed. Whisparr Sync setup is not finished. Finish the setup in Settings → Extensions → Whisparr Sync.",
    ],
  ])("a start %s says so", async (_named, answer, sentence) => {
    onRoute("GET", PREVIEW, HELD_COUNTS);
    await renderPage();
    onRoute("POST", RUN, answer);

    await confirmSync(userEvent.setup());

    const line = await screen.findByText(sentence.slice(0, sentence.indexOf(".") + 1), {
      exact: false,
    });
    expect(line.textContent).toBe(sentence);
    expect(markColor(line)).toBe("var(--color-amber-400)");
  });

  test("a start refused for the setup has the page name the check that failed", async () => {
    onRoute("GET", PREVIEW, HELD_COUNTS);
    await renderPage();
    onRoute("POST", RUN, errorAnswer(409, setupIncomplete("File renaming")));
    onRoute("GET", "setup", setupFailing({ kind: "renaming", reason: "renameFoldersOn" }));

    await confirmSync(userEvent.setup());

    expect(
      await screen.findByText(/^"Automatically Rename Folders and Files" is on/),
    ).toBeDefined();
  });

  test("starting a run clears a count that failed before it", async () => {
    const user = fakeClock();
    onRoute("GET", PREVIEW, HELD_COUNTS);
    await renderPage();

    onRoute("POST", PREVIEW, { jobId: null, refusal: "noInstanceConnected" });
    await user.click(countButton());
    expect(await screen.findByText(SYNC_COUNT_DID_NOT_FINISH)).toBeDefined();

    onRoute("POST", RUN, { jobId: "run-2", refusal: "none" });
    onRoute("GET", "/api/jobs/run-2", jobStatus("running"));
    onRoute("GET", PREVIEW, { ...NOTHING_COUNTED, syncRunning: true });
    await confirmSync(user);

    await waitFor(() => expect(isRunning()).toBe(true));

    onRoute("GET", "/api/jobs/run-2", jobStatus("completed"));
    onRoute("GET", PREVIEW, HELD_COUNTS);
    await advance(10_000);
    await waitFor(() => expect(figures()).toEqual(HELD_FIGURES));
    expect(screen.queryByText(SYNC_COUNT_DID_NOT_FINISH)).toBeNull();
  });

  test("a run the page finds already going is followed until it ends", async () => {
    fakeClock();
    onRoute("GET", PREVIEW, { ...NOTHING_COUNTED, syncRunning: true });
    await renderPage();
    await waitFor(() => expect(isRunning()).toBe(true));
    expect(document.activeElement).toBe(document.body);

    onRoute("GET", PREVIEW, HELD_COUNTS);
    await advance(4000);

    await waitFor(() => expect(figures()).toEqual(HELD_FIGURES));
    expect(countButton().getAttribute("aria-disabled")).toBeNull();

    const asked = callsTo("GET", PREVIEW).length;
    await advance(10_000);
    expect(callsTo("GET", PREVIEW)).toHaveLength(asked);
  });

  test("an accepted run says it started until the run stops, then reads the counts again", async () => {
    const user = fakeClock();
    onRoute("GET", PREVIEW, HELD_COUNTS);
    await renderPage();

    onRoute("POST", RUN, { jobId: "run-1", refusal: "none" });
    onRoute("GET", "/api/jobs/run-1", jobStatus("running"));
    await confirmSync(user);

    await waitFor(() => expect(isRunning()).toBe(true));
    // The control that was confirmed is gone, so the line that replaced it holds the focus.
    expect(document.activeElement?.textContent).toBe(SYNC_IS_RUNNING);
    expect(callsTo("POST", RUN)[0]?.body).toEqual({ alsoMonitor: false });
    await waitFor(() => expect(callsTo("GET", PREVIEW)).toHaveLength(2));

    onRoute(
      "GET",
      "/api/jobs/run-1",
      jobStatus("completed", {
        summary: "12 scenes added, 3 already in Whisparr.",
        unitsFailed: 0,
        unitsSkipped: 3,
      }),
    );
    await advance(10_000);

    await waitFor(() => expect(reasonsStated()).toEqual([]));
    expect(screen.getByText("12 scenes added, 3 already in Whisparr.")).toBeDefined();
    await waitFor(() => expect(callsTo("GET", PREVIEW)).toHaveLength(3));
  });

  test("a sync in which every scene failed says so over the counts it took again", async () => {
    const user = fakeClock();
    onRoute("GET", PREVIEW, HELD_COUNTS);
    await renderPage();

    onRoute("POST", RUN, { jobId: "run-4", refusal: "none" });
    onRoute("GET", "/api/jobs/run-4", jobStatus("running"));
    onRoute("GET", PREVIEW, { ...NOTHING_COUNTED, syncRunning: true });
    await confirmSync(user);
    await waitFor(() => expect(isRunning()).toBe(true));

    onRoute("GET", PREVIEW, {
      ...HELD_COUNTS,
      view: { ...COUNTS, notYetThere: 7 },
    });
    onRoute(
      "GET",
      "/api/jobs/run-4",
      jobStatus("failed", {
        error: "Nothing was added. Whisparr refused all 7 scenes.",
        summary: "Nothing was added. Whisparr refused all 7 scenes.",
        unitsFailed: 7,
      }),
    );
    await advance(10_000);

    expect(
      await screen.findByText("Nothing was added. Whisparr refused all 7 scenes."),
    ).toBeDefined();
    await waitFor(() =>
      expect(figures()).toEqual({ ...HELD_FIGURES, [SYNC_NOT_YET_IN_WHISPARR]: "7" }),
    );
  });
});

test.each<[string, EndedRun, string]>([
  ["finished", { kind: "done", line: "12 scenes added." }, "green"],
  ["had nothing to add", { kind: "nothingToDo", line: "Nothing was added." }, "green"],
  [
    "left a scene undone",
    { kind: "partly", failed: true, line: "12 scenes added, 4 refused by Whisparr." },
    "amber",
  ],
  ["was cancelled", { kind: "stopped", cancelled: true, line: "The job was cancelled." }, "amber"],
  [
    "failed",
    { kind: "stopped", cancelled: false, line: "Nothing was added. Whisparr is not connected." },
    "amber",
  ],
])("a sync that %s states its own line behind its own mark", (_named, run, hue) => {
  render(section({ counts: COUNTS, preview: CONTENT, run }));

  expect(statusLines()).toEqual([run.line]);
  expect(markColor(screen.getByText(run.line))).toBe(`var(--color-${hue}-400)`);
});

test("a sync whose status cannot be read any more is no longer shown as running", async () => {
  onRoute("GET", PREVIEW, HELD_COUNTS);
  onRoute("POST", RUN, { jobId: "run-3", refusal: "none" });
  onRoute("GET", "/api/jobs/run-3", errorAnswer(404));
  const hook = renderHook(() => useSyncLibrary(), {
    wrapper: ({ children }) => withQueryClient(children),
  });
  act(() => hook.result.current.sync());
  await waitFor(() => expect(hook.result.current.run?.kind).toBe("unknown"));
  expect(hook.result.current.syncRunning).toBe(false);
});
