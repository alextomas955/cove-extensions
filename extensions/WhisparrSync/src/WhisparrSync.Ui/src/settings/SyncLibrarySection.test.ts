// @vitest-environment jsdom
import { afterEach, beforeEach, describe, expect, test, vi } from "vitest";
import { createElement } from "react";
import type { QueryClient } from "@tanstack/react-query";
import { act, cleanup, render, renderHook, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { callsTo, hostCalls, jsonResponse, onRoute, resetHost } from "../common/lib/testHost";
import { withQueryClient } from "../common/lib/testQueryClient";
import { createSetupQueryClient, setupFailing } from "../common/lib/testSetup";

import {
  whisparrSyncGetSyncPreviewQueryKey,
  type BulkJobStatus,
  type CallbackView,
  type SetupCheckView,
  type SyncEnqueued,
  type SyncPreviewRead,
  type SyncPreviewView,
  type WhisparrSyncSettingsView,
} from "../wire";
import {
  RUN_WAS_NOT_STARTED,
  SETUP_COULD_NOT_BE_READ,
  unavailableUntilCheckPasses,
} from "../common/ui/copy";
import {
  minutesAgo,
  SYNC_ALREADY_IN_WHISPARR,
  SYNC_ALREADY_RUNNING,
  SYNC_ALSO_MONITOR,
  SYNC_IS_STARTING,
  SYNC_LIBRARY,
  SYNC_MONITORED_MAY_UPGRADE,
  SYNC_NOTHING_IDENTIFIED,
  SYNC_NOTHING_LEFT_TO_SYNC,
  SYNC_COUNT,
  SYNC_COUNT_AGAIN,
  SYNC_COUNT_DID_NOT_FINISH,
  SYNC_DID_NOT_FINISH,
  SYNC_IS_COUNTING,
  SYNC_NOT_YET_IN_WHISPARR,
  SYNC_RECOUNT_DID_NOT_FINISH,
  SYNC_REGISTERS_THE_SCENES_YOU_OWN,
} from "./settingsCopy";
import type { AsyncRegionState } from "../common/ui/asyncRegionLogic";
import type { SyncRunResult } from "./useSyncLibrary";

vi.mock("@cove/runtime/api", () => import("../common/lib/testHost"));

const { SyncLibrarySection } = await import("./SyncLibrarySection");
const { WhisparrSyncPage } = await import("./WhisparrSyncPage");
const { useSyncLibrary } = await import("./useSyncLibrary");

const NOW = Date.parse("2026-09-10T12:00:00Z");

const PREVIEW = "sync/preview";
const RUN = "sync/run";
const POLL_MS = 1500;

beforeEach(() => {
  resetHost();
});

afterEach(() => {
  cleanup();
  vi.useRealTimers();
});

const COUNTS: SyncPreviewView = {
  notYetThere: 5898,
  alreadyThere: 0,
  skipped: 1648,
  withNoFileRecorded: 0,
  countedAt: new Date(NOW - 30 * 60_000).toISOString(),
  source: "stashDb",
  endpoint: "https://stashdb.org/graphql",
};

// Copied from the page, so a sentence composed with the wrong source reads differently here.
const SKIPPED_LABEL = "Skipped, no StashDB ID";
const SKIPPED_REASON =
  "Whisparr finds scenes only by StashDB ID. Add StashDB IDs to these videos in the Tagger view of Videos. Then select Count again.";

const NO_COUNTS: SyncPreviewRead = {
  view: null,
  refusal: "none",
  syncRunning: false,
  lastSyncedAt: null,
  recountFailed: false,
};
const HELD_COUNTS: SyncPreviewRead = { ...NO_COUNTS, view: COUNTS };

function section(overrides: {
  counts?: SyncPreviewView | null;
  preview?: AsyncRegionState;
  counting?: boolean;
  recountFailed?: boolean;
  onCount?: () => void;
  setupReason?: string | null;
  connectionReason?: string | null;
  syncRunning?: boolean;
  runResult?: SyncRunResult | null;
  lastSyncedAt?: string | null;
  starting?: boolean;
  refused?: boolean;
  monitorAlso?: boolean;
  onMonitorAlso?: (checked: boolean) => void;
  onSync?: () => void;
}) {
  return createElement(SyncLibrarySection, {
    counts: overrides.counts ?? null,
    preview: overrides.preview ?? { status: "empty", outage: false },
    counting: overrides.counting ?? false,
    recountFailed: overrides.recountFailed ?? false,
    now: NOW,
    onCount: overrides.onCount ?? (() => undefined),
    setupReason: overrides.setupReason ?? null,
    connectionReason: overrides.connectionReason ?? null,
    syncRunning: overrides.syncRunning ?? false,
    runResult: overrides.runResult ?? null,
    lastSyncedAt: overrides.lastSyncedAt ?? null,
    starting: overrides.starting ?? false,
    refused: overrides.refused ?? false,
    monitorAlso: overrides.monitorAlso ?? false,
    onMonitorAlso: overrides.onMonitorAlso ?? (() => undefined),
    onSync: overrides.onSync ?? (() => undefined),
  });
}

const STORED_SETTINGS: WhisparrSyncSettingsView = {
  upgradeBehavior: "add",
  webAddress: "",
  linkAfterScan: false,
  performersInWhisparr: "inScenesYouOwn",
  connection: {
    address: "http://whisparr:6969",
    keyIsSet: true,
    recordedVersion: null,
    lastReachableAtUtc: null,
  },
};

// The section as the host mounts it: inside the settings page, with the page's other reads answered.
async function renderPage(setup?: SetupCheckView): Promise<QueryClient> {
  onRoute("GET", "settings", STORED_SETTINGS);
  onRoute("GET", "callback/status", {
    status: "notRegistered",
    secretHeader: "X-Cove-Whisparr-Sync-Secret",
    secret: "secret",
    registeredAddress: "",
    lastEventSecretPosition: null,
    lastImportAtUtc: null,
    refusal: null,
    registrationIsSafe: true,
    coveAddress: "",
    unreached: [],
  } satisfies CallbackView);
  onRoute("GET", "addressing/folder-mappings", { roots: [] });
  onRoute("GET", "import/banner", { roots: [], recordsContained: 0 });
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

/** What the card announces, without the regions that hold nothing. */
function statusLines(): string[] {
  return screen
    .getAllByRole("status")
    .map((line) => line.textContent)
    .filter((text) => text !== "");
}

function isRunning(): boolean {
  return statusLines().includes(SYNC_ALREADY_RUNNING);
}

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
    // No figure at all. Three zeros would read as a report that nothing would sync.
    expect(figures()).toEqual({});
    unmount();

    render(section({ lastSyncedAt: new Date(NOW - 3 * 60 * 60_000).toISOString() }));

    expect(isPrimary(countButton())).toBe(false);
    expect(screen.getByText("Last sync: 3 hours ago.")).toBeDefined();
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

  test("a finished count renders its figures, its age and what the skipped row means", () => {
    render(section({ counts: COUNTS, preview: { status: "content", outage: false } }));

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

  test("a failed count renders the failure sentence and no figure", () => {
    render(section({ counts: COUNTS, preview: { status: "failed", outage: false } }));

    expect(screen.getByText(SYNC_COUNT_DID_NOT_FINISH)).toBeDefined();
    expect(figures()).toEqual({});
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

describe("the count control", () => {
  test("it is named for a first press before a result and for a recount after one", () => {
    const { unmount } = render(section({ counts: null }));
    expect(countButton().textContent).toBe(SYNC_COUNT);
    unmount();

    render(section({ counts: COUNTS, preview: { status: "content", outage: false } }));
    expect(countButton().textContent).toContain(SYNC_COUNT_AGAIN);
  });

  test("while a count is in flight it cannot be pressed and its name carries the reason", () => {
    render(section({ counting: true, preview: { status: "reading", outage: false } }));

    const control = countButton();
    expect(control.getAttribute("aria-disabled")).toBe("true");
    expect(control.getAttribute("aria-label")).toContain(SYNC_IS_COUNTING);
    // One, beside the sentence. A second on the control would mark the same wait twice.
    expect(spinners()).toHaveLength(1);
  });

  test("after a failed count it is pressable again, and the failure is not on it", async () => {
    const pressed = vi.fn();
    render(
      section({ counts: null, preview: { status: "failed", outage: false }, onCount: pressed }),
    );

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

describe("the count control and the connection", () => {
  test("while the connection check fails the page draws no sync card", async () => {
    onRoute("GET", PREVIEW, NO_COUNTS);
    await renderPage(
      setupFailing({ kind: "connection", subject: null, reason: "keyRejected", agreement: null }),
    );

    expect(screen.getByRole("heading", { name: "Set up Whisparr Sync" })).toBeDefined();
    expect(screen.queryByRole("heading", { name: "Library sync" })).toBeNull();
  });

  test("while a later setup step is outstanding the page offers the count, and the sync says which check it waits for", async () => {
    onRoute("GET", PREVIEW, HELD_COUNTS);
    await renderPage(
      setupFailing({ kind: "callback", subject: null, reason: "notRegistered", agreement: null }),
    );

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
    onRoute("GET", PREVIEW, NO_COUNTS);
    await renderPage();

    expect(callsTo("GET", PREVIEW)).toHaveLength(1);
    expect(hostCalls.filter((call) => call.method !== "GET")).toEqual([]);
    expect(countButton().getAttribute("aria-disabled")).toBeNull();
  });

  test("a refused enqueue is a failed count", async () => {
    onRoute("GET", PREVIEW, NO_COUNTS);
    await renderPage();

    onRoute("POST", PREVIEW, { jobId: null, refusal: "noInstanceConnected" });
    await userEvent.click(countButton());

    expect(await screen.findByText(SYNC_COUNT_DID_NOT_FINISH)).toBeDefined();
    expect(countButton().getAttribute("aria-disabled")).toBeNull();
  });

  // The counts are read again whenever the window regains focus, and on a save or a test of the
  // stored connection. Such a read answers no counts while Whisparr is down.
  test("a failed count stands when the counts are read again", async () => {
    onRoute("GET", PREVIEW, NO_COUNTS);
    const client = await renderPage();

    onRoute("POST", PREVIEW, { jobId: null, refusal: "noInstanceConnected" });
    await userEvent.click(countButton());
    expect(await screen.findByText(SYNC_COUNT_DID_NOT_FINISH)).toBeDefined();

    // The second answer differs from the first only in a line the card draws, so its arrival shows.
    onRoute("GET", PREVIEW, {
      ...NO_COUNTS,
      lastSyncedAt: new Date(Date.now() - 3.5 * 60 * 60_000).toISOString(),
    });
    await act(() => client.invalidateQueries({ queryKey: whisparrSyncGetSyncPreviewQueryKey() }));

    expect(await screen.findByText("Last sync: 3 hours ago.")).toBeDefined();
    expect(screen.getByText(SYNC_COUNT_DID_NOT_FINISH)).toBeDefined();
  });

  test("a count the last sync could not take says so, until a count from the page fails", async () => {
    onRoute("GET", PREVIEW, { ...NO_COUNTS, recountFailed: true });
    await renderPage();

    expect(await screen.findByText(SYNC_RECOUNT_DID_NOT_FINISH)).toBeDefined();

    onRoute("POST", PREVIEW, { jobId: null, refusal: "noInstanceConnected" });
    await userEvent.click(countButton());

    expect(await screen.findByText(SYNC_COUNT_DID_NOT_FINISH)).toBeDefined();
    expect(screen.queryByText(SYNC_RECOUNT_DID_NOT_FINISH)).toBeNull();
  });

  test("a job that reports failed is a failed count", async () => {
    onRoute("GET", PREVIEW, NO_COUNTS);
    await renderPage();

    onRoute("POST", PREVIEW, { jobId: "job-1", refusal: "none" });
    onRoute("GET", "job-status/job-1", { id: "job-1", status: "failed" });
    await userEvent.click(countButton());

    expect(await screen.findByText(SYNC_COUNT_DID_NOT_FINISH)).toBeDefined();
    expect(countButton().getAttribute("aria-disabled")).toBeNull();
  });

  test("a job the server can no longer find is a failed count", async () => {
    const user = fakeClock();
    onRoute("GET", PREVIEW, NO_COUNTS);
    await renderPage();

    onRoute("POST", PREVIEW, { jobId: "job-2", refusal: "none" });
    onRoute("GET", "job-status/job-2", () =>
      jsonResponse({ status: 404, title: "Not Found", detail: "No job job-2." }, 404),
    );
    await user.click(countButton());

    expect(await screen.findByText(SYNC_COUNT_DID_NOT_FINISH)).toBeDefined();
    // Asked once: a missing job is not asked about again.
    await advance(5000);
    expect(callsTo("GET", "job-status/job-2")).toHaveLength(1);
    expect(countButton().getAttribute("aria-disabled")).toBeNull();
  });

  test("a completed job's counts reach the region as content and are announced, and the poll stops", async () => {
    const user = fakeClock();
    onRoute("GET", PREVIEW, NO_COUNTS);
    await renderPage();

    onRoute("POST", PREVIEW, { jobId: "job-3", refusal: "none" });
    onRoute("GET", "job-status/job-3", { id: "job-3", status: "running" });
    await user.click(countButton());

    expect(await screen.findByText(SYNC_IS_COUNTING)).toBeDefined();
    await waitFor(() => {
      expect(callsTo("GET", "job-status/job-3")).toHaveLength(1);
    });

    onRoute("GET", "job-status/job-3", { id: "job-3", status: "completed" });
    onRoute("GET", PREVIEW, HELD_COUNTS);
    await advance(POLL_MS);

    expect(await screen.findByText(SYNC_NOT_YET_IN_WHISPARR)).toBeDefined();
    expect(figures()).toEqual(HELD_FIGURES);
    expect(screen.getAllByRole("status").map((region) => region.textContent)).toContain(
      "Count finished: 5,898 not yet in Whisparr, 0 already in Whisparr, 1,648 skipped with no StashDB ID.",
    );
    expect(screen.queryByText(SYNC_IS_COUNTING)).toBeNull();
    expect(countButton().getAttribute("aria-disabled")).toBeNull();

    // The poll stopped on the terminal state: a later tick asks nothing more.
    const asked = hostCalls.length;
    await advance(5000);
    expect(hostCalls.length).toBe(asked);
  });
});

const CONTENT: AsyncRegionState = { status: "content", outage: false };

const EVERY_SYNC_REASON = [
  SYNC_IS_STARTING,
  SYNC_IS_COUNTING,
  SYNC_NOTHING_LEFT_TO_SYNC,
  SYNC_NOTHING_IDENTIFIED,
];

function reasonsStated(): string[] {
  const name = syncButton().getAttribute("aria-label") ?? "";
  return EVERY_SYNC_REASON.filter((reason) => name.includes(reason));
}

function confirmDialog(): HTMLElement {
  return screen.getByRole("dialog", { name: SYNC_LIBRARY });
}

describe("the monitor choice", () => {
  test("it is off on every render, and nothing was read to answer that", () => {
    render(section({ counts: COUNTS, preview: CONTENT }));

    expect(
      screen.getByRole("switch", { name: SYNC_ALSO_MONITOR }).getAttribute("aria-checked"),
    ).toBe("false");
    expect(hostCalls).toEqual([]);
  });

  test("flipping it reports the new state and issues no request", async () => {
    const chosen = vi.fn();
    render(section({ counts: COUNTS, preview: CONTENT, onMonitorAlso: chosen }));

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

  test("while the run starts it cannot be made, and says why", async () => {
    const chosen = vi.fn();
    render(section({ counts: COUNTS, preview: CONTENT, starting: true, onMonitorAlso: chosen }));

    const choice = screen.getByRole<HTMLButtonElement>("switch", {
      name: (name) => name.startsWith(SYNC_ALSO_MONITOR) && name.endsWith(SYNC_IS_STARTING),
    });
    expect(choice.disabled).toBe(true);

    await userEvent.click(choice);
    expect(chosen).not.toHaveBeenCalled();
  });
});

describe("the sync control states one reason at a time", () => {
  test("it sits in the count control's row", () => {
    render(section({ counts: COUNTS, preview: CONTENT }));

    expect(syncButton().closest("[aria-busy]")).toBe(countButton().closest("[aria-busy]"));
  });

  test("the enqueue in flight leaves the control disabled and says so", () => {
    render(section({ counts: COUNTS, preview: CONTENT, starting: true }));

    expect(reasonsStated()).toEqual([SYNC_IS_STARTING]);
    expect(syncButton().getAttribute("aria-disabled")).toBe("true");
  });

  test("a count in flight leaves the control disabled and says so", () => {
    render(section({ counts: COUNTS, preview: CONTENT, counting: true }));

    expect(reasonsStated()).toEqual([SYNC_IS_COUNTING]);
    expect(syncButton().getAttribute("aria-disabled")).toBe("true");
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

  test("a refused enqueue leaves it pressable, with the refusal beneath it", () => {
    render(section({ counts: COUNTS, preview: CONTENT, refused: true }));

    expect(syncButton().getAttribute("aria-disabled")).toBeNull();
    expect(reasonsStated()).toEqual([]);
    expect(screen.getByText(RUN_WAS_NOT_STARTED)).toBeDefined();
  });
});

describe("the confirmation in front of the run", () => {
  test("pressing sync opens it, names the figures, and enqueues nothing yet", async () => {
    const started = vi.fn();
    render(section({ counts: COUNTS, preview: CONTENT, onSync: started }));

    await userEvent.click(syncButton());

    const opened = confirmDialog();
    expect(opened.textContent).toContain(
      "Adds 5,898 new scenes to Whisparr and links your files to them",
    );
    expect(opened.textContent).toContain("skipping 1,648 with no StashDB ID");
    expect(opened.textContent).toContain("Nothing is monitored or downloaded.");
    // Its confirm control carries the same words as the control that opened it.
    expect(within(opened).getByRole("button", { name: SYNC_LIBRARY })).toBeDefined();

    // It reads what it states from memory: no request, and nothing in flight to spin over.
    expect(hostCalls).toEqual([]);
    expect(within(opened).queryByRole("status")).toBeNull();
    expect(started).not.toHaveBeenCalled();
  });

  test("cancelling closes it and changes nothing", async () => {
    const started = vi.fn();
    render(section({ counts: COUNTS, preview: CONTENT, onSync: started }));

    await userEvent.click(syncButton());
    await userEvent.click(within(confirmDialog()).getByRole("button", { name: "Cancel" }));

    expect(screen.queryByRole("dialog")).toBeNull();
    expect(started).not.toHaveBeenCalled();
  });

  test("confirming closes it and starts the run once", async () => {
    const started = vi.fn();
    render(section({ counts: COUNTS, preview: CONTENT, onSync: started }));

    await userEvent.click(syncButton());
    await userEvent.click(within(confirmDialog()).getByRole("button", { name: SYNC_LIBRARY }));

    expect(screen.queryByRole("dialog")).toBeNull();
    expect(started).toHaveBeenCalledOnce();
  });

  test("with the choice on, it says what monitoring will do", async () => {
    render(section({ counts: COUNTS, preview: CONTENT, monitorAlso: true }));

    await userEvent.click(syncButton());

    expect(confirmDialog().textContent).toContain("Whisparr monitors each one.");
  });
});

describe("the run the section enqueues", () => {
  async function confirmSync(user: ReturnType<typeof userEvent.setup>): Promise<void> {
    await user.click(await screen.findByRole("button", { name: startsWith(SYNC_LIBRARY) }));
    await user.click(within(confirmDialog()).getByRole("button", { name: SYNC_LIBRARY }));
  }

  test("a refused enqueue says the run was not started", async () => {
    onRoute("GET", PREVIEW, HELD_COUNTS);
    await renderPage();

    onRoute("POST", RUN, { jobId: null, refusal: "alreadyRunning" } satisfies SyncEnqueued);
    await confirmSync(userEvent.setup());

    expect(await screen.findByText(RUN_WAS_NOT_STARTED)).toBeDefined();
    expect(reasonsStated()).toEqual([]);
  });

  test("starting a run clears a count that failed before it", async () => {
    onRoute("GET", PREVIEW, HELD_COUNTS);
    await renderPage();

    onRoute("POST", PREVIEW, { jobId: null, refusal: "noInstanceConnected" });
    await userEvent.click(countButton());
    expect(await screen.findByText(SYNC_COUNT_DID_NOT_FINISH)).toBeDefined();

    onRoute("POST", RUN, { jobId: "run-2", refusal: "none" } satisfies SyncEnqueued);
    onRoute("GET", "job-status/run-2", { id: "run-2", status: "running" });
    onRoute("GET", PREVIEW, { ...NO_COUNTS, syncRunning: true });
    await confirmSync(userEvent.setup());

    await waitFor(() => {
      expect(isRunning()).toBe(true);
    });
    expect(screen.queryByText(SYNC_COUNT_DID_NOT_FINISH)).toBeNull();
  });

  test("a run the page finds already going is followed until it ends", async () => {
    fakeClock();
    onRoute("GET", PREVIEW, { ...NO_COUNTS, syncRunning: true });
    await renderPage();
    await waitFor(() => {
      expect(isRunning()).toBe(true);
    });
    expect(document.activeElement).toBe(document.body);

    onRoute("GET", PREVIEW, HELD_COUNTS);
    await advance(4000);

    await waitFor(() => {
      expect(figures()).toEqual(HELD_FIGURES);
    });
    expect(countButton().getAttribute("aria-disabled")).toBeNull();

    const asked = callsTo("GET", PREVIEW).length;
    await advance(10_000);
    expect(callsTo("GET", PREVIEW)).toHaveLength(asked);
  });

  test("an accepted run says it started until the run stops, then reads the counts again", async () => {
    const user = fakeClock();
    onRoute("GET", PREVIEW, HELD_COUNTS);
    await renderPage();

    onRoute("POST", RUN, { jobId: "run-1", refusal: "none" } satisfies SyncEnqueued);
    onRoute("GET", "job-status/run-1", { id: "run-1", status: "running" });
    await confirmSync(user);

    await waitFor(() => {
      expect(isRunning()).toBe(true);
    });
    // The control that was confirmed is gone, so the line that replaced it holds the focus.
    expect(document.activeElement?.textContent).toBe(SYNC_ALREADY_RUNNING);
    expect(callsTo("POST", RUN)[0]?.body).toEqual({ alsoMonitor: false });
    await waitFor(() => {
      expect(callsTo("GET", PREVIEW)).toHaveLength(2);
    });

    onRoute("GET", "job-status/run-1", {
      id: "run-1",
      status: "completed",
      summary: "12 scenes added, 3 already in Whisparr.",
      entitiesRefused: 0,
      entitiesPassedOver: 3,
    });
    await advance(10_000);

    await waitFor(() => {
      expect(reasonsStated()).toEqual([]);
    });
    expect(screen.getByText("12 scenes added, 3 already in Whisparr.")).toBeDefined();
    await waitFor(() => {
      expect(callsTo("GET", PREVIEW)).toHaveLength(3);
    });
  });

  test("a sync in which every scene failed says so over the counts it took again", async () => {
    const user = fakeClock();
    onRoute("GET", PREVIEW, HELD_COUNTS);
    await renderPage();

    onRoute("POST", RUN, { jobId: "run-4", refusal: "none" } satisfies SyncEnqueued);
    onRoute("GET", "job-status/run-4", { id: "run-4", status: "running" });
    onRoute("GET", PREVIEW, { ...NO_COUNTS, syncRunning: true });
    await confirmSync(user);
    await waitFor(() => {
      expect(isRunning()).toBe(true);
    });

    onRoute("GET", PREVIEW, {
      ...HELD_COUNTS,
      view: { ...COUNTS, notYetThere: 7 },
    });
    onRoute("GET", "job-status/run-4", {
      id: "run-4",
      status: "failed",
      error: "0 scenes added, 7 failed.",
      summary: "0 scenes added, 7 failed.",
      entitiesRefused: 7,
    });
    await advance(10_000);

    expect(await screen.findByText("0 scenes added, 7 failed.")).toBeDefined();
    await waitFor(() => {
      expect(figures()).toEqual({ ...HELD_FIGURES, [SYNC_NOT_YET_IN_WHISPARR]: "7" });
    });
  });

  test("a run is followed to its result through a status read that got no answer", async () => {
    const user = fakeClock();
    onRoute("GET", PREVIEW, HELD_COUNTS);
    await renderPage();

    onRoute("POST", RUN, { jobId: "run-6", refusal: "none" } satisfies SyncEnqueued);
    onRoute("GET", "job-status/run-6", () =>
      callsTo("GET", "job-status/run-6").length === 1
        ? Promise.reject(new Error("the connection dropped"))
        : jsonResponse({
            id: "run-6",
            status: "completed",
            summary: "12 scenes added, 3 already in Whisparr.",
            entitiesRefused: 0,
            entitiesPassedOver: 3,
          }),
    );
    await confirmSync(user);
    await advance(10_000);

    expect(await screen.findByText("12 scenes added, 3 already in Whisparr.")).toBeDefined();
  });
});

// Cove's job record carries only counts, so the card names no place the reason for a failed scene
// could be read.
test("a run where scenes failed states the job's own result and nothing more", () => {
  render(
    section({
      counts: COUNTS,
      preview: CONTENT,
      runResult: { kind: "warning", line: "120 scenes added, 4 failed." },
    }),
  );

  expect(statusLines()).toEqual(["120 scenes added, 4 failed."]);
});

describe("how the sync this page started ended", () => {
  async function resultOf(run: Partial<BulkJobStatus>): Promise<SyncRunResult | null> {
    onRoute("GET", PREVIEW, HELD_COUNTS);
    onRoute("POST", RUN, { jobId: "run-3", refusal: "none" } satisfies SyncEnqueued);
    onRoute("GET", "job-status/run-3", { id: "run-3", error: null, summary: null, ...run });
    const hook = renderHook(() => useSyncLibrary(), {
      wrapper: ({ children }) => withQueryClient(children),
    });
    act(() => {
      hook.result.current.sync();
    });
    await waitFor(() => {
      expect(callsTo("GET", "job-status/run-3")).toHaveLength(1);
      expect(hook.result.current.syncRunning).toBe(false);
    });
    return hook.result.current.runResult;
  }

  test.each<[string, Partial<BulkJobStatus>, SyncRunResult]>([
    [
      "completed",
      { status: "completed", summary: "12 scenes added.", entitiesRefused: 0 },
      { kind: "success", line: "12 scenes added." },
    ],
    [
      "completed with failed scenes",
      { status: "completed", summary: "12 scenes added, 4 failed.", entitiesRefused: 4 },
      { kind: "warning", line: "12 scenes added, 4 failed." },
    ],
    [
      "failed",
      { status: "failed", summary: "Nothing was added. Whisparr is not connected." },
      { kind: "error", line: "Nothing was added. Whisparr is not connected." },
    ],
    [
      "failed with an error alone",
      { status: "failed", error: "Whisparr stopped answering." },
      { kind: "error", line: "Whisparr stopped answering." },
    ],
    [
      "was cancelled before it started",
      { status: "cancelled" },
      { kind: "error", line: SYNC_DID_NOT_FINISH },
    ],
  ])("a run that %s states its own line", async (_named, run, expected) => {
    expect(await resultOf(run)).toEqual(expected);
  });
});

describe("nothing the host says about the run reaches a reader", () => {
  // The host writes its own unit line into a unit-mode job's status and the wire carries it
  // through unaltered. Built as data so the section cannot match on it.
  const HOST_SAID = {
    summary: "4,132 of 5,898 units succeeded",
    subTask: "unit 4,132 of 5,898",
    progress: 7013,
  };

  test("a job status carrying its summary, sub-task and progress renders none of them", async () => {
    const user = fakeClock();
    onRoute("GET", PREVIEW, NO_COUNTS);
    await renderPage();

    onRoute("POST", PREVIEW, { jobId: "job-4", refusal: "none" });
    onRoute("GET", "job-status/job-4", {
      id: "job-4",
      status: "running",
      error: null,
      ...HOST_SAID,
    });
    await user.click(countButton());
    await advance(POLL_MS);
    await waitFor(() => {
      expect(callsTo("GET", "job-status/job-4").length).toBeGreaterThan(1);
    });

    const shown = document.body.textContent;
    for (const fragment of [HOST_SAID.summary, HOST_SAID.subTask, String(HOST_SAID.progress)]) {
      expect(shown).not.toContain(fragment);
    }
  });
});

describe("the section's own sentences", () => {
  test("it states what a run registers and what a reader can do about the skipped row", () => {
    render(section({ counts: COUNTS, preview: CONTENT }));

    expect(screen.getByText(SYNC_REGISTERS_THE_SCENES_YOU_OWN)).toBeDefined();
    expect(screen.getByText(SKIPPED_REASON, { exact: false })).toBeDefined();
  });
});
