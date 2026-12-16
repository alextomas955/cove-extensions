// @vitest-environment jsdom
import { afterEach, beforeEach, describe, expect, test, vi } from "vitest";
import { createElement } from "react";
import type { QueryClient } from "@tanstack/react-query";
import { act, cleanup, render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { callsTo, hostCalls, jsonResponse, onRoute, resetHost } from "../common/lib/testHost";
import { withQueryClient } from "../common/lib/testQueryClient";
import { createSetupQueryClient, setupFailing } from "../common/lib/testSetup";

import {
  whisparrSyncGetSyncPreviewQueryKey,
  type CallbackView,
  type SetupCheckView,
  type SyncEnqueued,
  type SyncPreviewRead,
  type SyncPreviewView,
  type WhisparrSyncSettingsView,
} from "../wire";
import { ACTION_REFRESH, RUN_WAS_NOT_STARTED } from "../common/ui/copy";
import {
  minutesAgo,
  SYNC_ALREADY_IN_WHISPARR,
  SYNC_ALREADY_RUNNING,
  SYNC_ALSO_MONITOR,
  SYNC_IS_STARTING,
  SYNC_LIBRARY,
  SYNC_LINK_AFTER_SCAN,
  SYNC_LINK_AFTER_SCAN_HELPER,
  SYNC_MONITORED_MAY_UPGRADE,
  SYNC_NO_FILE_RECORDED,
  SYNC_NEEDS_A_COUNT_FIRST,
  SYNC_NOTHING_LEFT_TO_SYNC,
  SYNC_RUNS_IN_THE_JOB_DRAWER,
  SYNC_COUNT,
  SYNC_COUNTING,
  SYNC_COUNTS_AGAIN_WHEN_IT_ENDS,
  SYNC_COUNT_DID_NOT_FINISH,
  SYNC_IS_COUNTING,
  SYNC_NOTHING_COUNTED_YET,
  SYNC_NOT_YET_IN_WHISPARR,
  SYNC_RECOUNT_DID_NOT_FINISH,
  SYNC_REGISTERS_THE_SCENES_YOU_OWN,
} from "./settingsCopy";
import type { AsyncRegionState } from "../common/ui/asyncRegionLogic";

vi.mock("@cove/runtime/api", () => import("../common/lib/testHost"));

const { SyncLibrarySection } = await import("./SyncLibrarySection");
const { WhisparrSyncPage } = await import("./WhisparrSyncPage");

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
  "Whisparr finds scenes only by their StashDB ID, so Cove skips videos with no StashDB Remote ID. Use Cove's Tagger to match more videos to StashDB, then count again.";

const NO_COUNTS: SyncPreviewRead = {
  view: null,
  refusal: "none",
  syncRunning: false,
  lastSyncedAt: null,
  recountFailed: false,
};
const HELD_COUNTS: SyncPreviewRead = { ...NO_COUNTS, view: COUNTS };

// Copied from the page, which states it while the connection check fails.
const CONNECTION_FAILED =
  "Whisparr Sync is not set up. This check failed: Whisparr connection. Settings → Extensions → Whisparr Sync says what to change.";

function section(overrides: {
  counts?: SyncPreviewView | null;
  preview?: AsyncRegionState;
  counting?: boolean;
  recountFailed?: boolean;
  onCount?: () => void;
  setupReason?: string | null;
  sharedReason?: string | null;
  connectionReason?: string | null;
  syncRunning?: boolean;
  lastSyncedAt?: string | null;
  starting?: boolean;
  started?: boolean;
  refused?: boolean;
  monitorAlso?: boolean;
  onMonitorAlso?: (checked: boolean) => void;
  onSync?: () => void;
  linkAfterScan?: boolean | null;
  onLinkAfterScan?: (checked: boolean) => void;
}) {
  return createElement(SyncLibrarySection, {
    counts: overrides.counts ?? null,
    preview: overrides.preview ?? { status: "empty", outage: false },
    counting: overrides.counting ?? false,
    recountFailed: overrides.recountFailed ?? false,
    now: NOW,
    onCount: overrides.onCount ?? (() => undefined),
    setupReason: overrides.setupReason ?? null,
    sharedReason: overrides.sharedReason ?? null,
    connectionReason: overrides.connectionReason ?? null,
    syncRunning: overrides.syncRunning ?? false,
    lastSyncedAt: overrides.lastSyncedAt ?? null,
    starting: overrides.starting ?? false,
    started: overrides.started ?? false,
    refused: overrides.refused ?? false,
    monitorAlso: overrides.monitorAlso ?? false,
    onMonitorAlso: overrides.onMonitorAlso ?? (() => undefined),
    onSync: overrides.onSync ?? (() => undefined),
    linkAfterScan: overrides.linkAfterScan ?? false,
    onLinkAfterScan: overrides.onLinkAfterScan ?? (() => undefined),
  });
}

const STORED_SETTINGS: WhisparrSyncSettingsView = {
  upgradeBehavior: "add",
  webAddress: "",
  linkAfterScan: false,
  connection: {
    address: "http://whisparr:6969",
    keyIsSet: true,
    recordedVersion: null,
    versionVerifiedAtUtc: null,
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
  } satisfies CallbackView);
  onRoute("GET", "addressing/folder-mappings", { roots: [] });
  onRoute("GET", "import/banner", { roots: [], recordsContained: 0, lastContainedAtUtc: null });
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
    name: (name) => name.startsWith(SYNC_COUNT) || name.startsWith(ACTION_REFRESH),
  });
}

function syncButton(): HTMLButtonElement {
  return screen.getByRole<HTMLButtonElement>("button", { name: startsWith(SYNC_LIBRARY) });
}

function spinners(): Element[] {
  return [...document.body.querySelectorAll("svg.animate-spin")];
}

function countRows(): { label: string; value: string }[] {
  return [...document.body.querySelectorAll(".items-baseline")].map((row) => ({
    label: row.firstElementChild?.textContent ?? "",
    value: row.lastElementChild?.textContent ?? "",
  }));
}

describe("the preview's four slots", () => {
  test("before any count the empty sentence renders and no count row does", () => {
    render(section({ preview: { status: "empty", outage: false } }));

    expect(screen.getByText(SYNC_NOTHING_COUNTED_YET)).toBeDefined();
    // No row at all. Three zeros would read as a report that nothing would sync.
    expect(countRows()).toEqual([]);
    expect(screen.queryByText(SYNC_NOT_YET_IN_WHISPARR)).toBeNull();
  });

  test("while the count runs a spinner and the counting sentence render, and the region is busy", () => {
    const { container } = render(
      section({ preview: { status: "reading", outage: false }, counting: true }),
    );

    expect(screen.getByText(SYNC_COUNTING)).toBeDefined();
    expect(spinners().length).toBeGreaterThan(0);
    expect(container.querySelector('[aria-busy="true"]')).not.toBeNull();
    expect(countRows()).toEqual([]);
  });

  test("a finished count renders four rows, its age and what the skipped row means", () => {
    render(section({ counts: COUNTS, preview: { status: "content", outage: false } }));

    expect(countRows()).toEqual([
      { label: SYNC_NOT_YET_IN_WHISPARR, value: "5,898" },
      // A zero still renders its own label, so the reader is not left to infer which row is missing.
      { label: SYNC_ALREADY_IN_WHISPARR, value: "0" },
      { label: SYNC_NO_FILE_RECORDED, value: "0" },
      { label: SKIPPED_LABEL, value: "1,648" },
    ]);
    expect(screen.getByText(`Counted ${minutesAgo(30)}.`, { exact: false })).toBeDefined();
    expect(screen.getByText(SKIPPED_REASON, { exact: false })).toBeDefined();
  });

  test("a failed count renders the failure sentence and no count row", () => {
    render(section({ counts: COUNTS, preview: { status: "failed", outage: false } }));

    expect(screen.getByText(SYNC_COUNT_DID_NOT_FINISH)).toBeDefined();
    expect(countRows()).toEqual([]);
  });

  test("a failed recount over held counts states the failure above them", () => {
    render(section({ counts: COUNTS, preview: { status: "content", outage: true } }));

    expect(screen.getByText(SYNC_COUNT_DID_NOT_FINISH)).toBeDefined();
    expect(countRows()).toHaveLength(4);
  });

  test("while a run is in flight with no counts held, the region says when they come back", () => {
    render(section({ syncRunning: true }));

    expect(screen.getByText(SYNC_COUNTS_AGAIN_WHEN_IT_ENDS)).toBeDefined();
    expect(screen.queryByText(SYNC_NOTHING_COUNTED_YET)).toBeNull();
  });
});

describe("the count control", () => {
  test("it is named for a first press before a result and for a recount after one", () => {
    const { unmount } = render(section({ counts: null }));
    expect(countButton().textContent).toBe(SYNC_COUNT);
    unmount();

    render(section({ counts: COUNTS, preview: { status: "content", outage: false } }));
    expect(countButton().textContent).toContain(ACTION_REFRESH);
  });

  test("while a count is in flight it cannot be pressed and its name carries the reason", () => {
    render(section({ counting: true, preview: { status: "reading", outage: false } }));

    const control = countButton();
    expect(control.disabled).toBe(true);
    expect(control.textContent).toContain(SYNC_IS_COUNTING);
    // Two: the one the reading slot draws, and the one beside the control it cannot be pressed on.
    expect(spinners()).toHaveLength(2);
  });

  test("after a failed count it is pressable again, and the failure is not on it", async () => {
    const pressed = vi.fn();
    render(
      section({ counts: null, preview: { status: "failed", outage: false }, onCount: pressed }),
    );

    const control = countButton();
    expect(control.disabled).toBe(false);
    expect(control.textContent).not.toContain(SYNC_COUNT_DID_NOT_FINISH);

    await userEvent.click(control);
    expect(pressed).toHaveBeenCalledOnce();
  });
});

describe("the skipped figure", () => {
  test("links to Cove's videos with no Remote ID under the counted endpoint, in the Tagger view", () => {
    render(section({ counts: COUNTS, preview: CONTENT }));

    const link = screen.getByRole<HTMLAnchorElement>("link", {
      name: "Show the 1,648 skipped videos in Cove",
    });
    expect(link.textContent).toBe("1,648");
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

    expect(countRows()[3]).toEqual({ label: SKIPPED_LABEL, value: "0" });
    expect(screen.queryByRole("link")).toBeNull();
  });
});

describe("the count control and the connection", () => {
  test("while the connection check fails it cannot be pressed, and says which check failed", async () => {
    onRoute("GET", PREVIEW, NO_COUNTS);
    await renderPage(
      setupFailing({ kind: "connection", subject: null, reason: "keyRejected", agreement: null }),
    );

    const control = countButton();
    expect(control.disabled).toBe(true);
    expect(control.textContent).toContain(CONNECTION_FAILED);
  });

  test("while a library sync runs it cannot be pressed, and says so", () => {
    render(section({ syncRunning: true }));

    const control = countButton();
    expect(control.disabled).toBe(true);
    expect(control.textContent).toContain(SYNC_ALREADY_RUNNING);
  });
});

describe("every way a count can fail leaves the same failed state", () => {
  test("nothing is counted on mount: the read starts no run", async () => {
    onRoute("GET", PREVIEW, NO_COUNTS);
    await renderPage();

    expect(await screen.findByText(SYNC_NOTHING_COUNTED_YET)).toBeDefined();
    expect(callsTo("GET", PREVIEW)).toHaveLength(1);
    expect(hostCalls.filter((call) => call.method !== "GET")).toEqual([]);
    expect(countButton().disabled).toBe(false);
  });

  test("a refused enqueue is a failed count", async () => {
    onRoute("GET", PREVIEW, NO_COUNTS);
    await renderPage();

    onRoute("POST", PREVIEW, { jobId: null, refusal: "noInstanceConnected" });
    await userEvent.click(countButton());

    expect(await screen.findByText(SYNC_COUNT_DID_NOT_FINISH)).toBeDefined();
    expect(countButton().disabled).toBe(false);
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

    expect(await screen.findByText("Last synced 3 hours ago.")).toBeDefined();
    expect(screen.getByText(SYNC_COUNT_DID_NOT_FINISH)).toBeDefined();
    expect(screen.queryByText(SYNC_NOTHING_COUNTED_YET)).toBeNull();
  });

  test("a count the last sync could not take says so, until a count from the page fails", async () => {
    onRoute("GET", PREVIEW, { ...NO_COUNTS, recountFailed: true });
    await renderPage();

    expect(await screen.findByText(SYNC_RECOUNT_DID_NOT_FINISH)).toBeDefined();
    expect(screen.queryByText(SYNC_NOTHING_COUNTED_YET)).toBeNull();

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
    expect(countButton().disabled).toBe(false);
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
    expect(countButton().disabled).toBe(false);
  });

  test("a completed job's counts reach the region as content, and the poll stops", async () => {
    const user = fakeClock();
    onRoute("GET", PREVIEW, NO_COUNTS);
    await renderPage();

    onRoute("POST", PREVIEW, { jobId: "job-3", refusal: "none" });
    onRoute("GET", "job-status/job-3", { id: "job-3", status: "running" });
    await user.click(countButton());

    expect(await screen.findByText(SYNC_COUNTING)).toBeDefined();
    await waitFor(() => {
      expect(callsTo("GET", "job-status/job-3")).toHaveLength(1);
    });

    onRoute("GET", "job-status/job-3", { id: "job-3", status: "completed" });
    onRoute("GET", PREVIEW, HELD_COUNTS);
    await advance(POLL_MS);

    expect(await screen.findByText(SYNC_NOT_YET_IN_WHISPARR)).toBeDefined();
    expect(countRows().map((row) => row.value)).toEqual(["5,898", "0", "0", "1,648"]);
    expect(screen.queryByText(SYNC_COUNTING)).toBeNull();
    expect(countButton().disabled).toBe(false);

    // The poll stopped on the terminal state: a later tick asks nothing more.
    const asked = hostCalls.length;
    await advance(5000);
    expect(hostCalls.length).toBe(asked);
  });
});

const CONTENT: AsyncRegionState = { status: "content", outage: false };

const PAGE_COULD_NOT_READ_THE_CONNECTION =
  "Cove could not read the stored connection, so nothing here can act on it yet.";

const EVERY_SYNC_REASON = [
  PAGE_COULD_NOT_READ_THE_CONNECTION,
  SYNC_ALREADY_RUNNING,
  SYNC_IS_STARTING,
  SYNC_IS_COUNTING,
  SYNC_NEEDS_A_COUNT_FIRST,
  SYNC_NOTHING_LEFT_TO_SYNC,
];

function reasonsStated(): string[] {
  const name = syncButton().textContent;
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

  test("while a run is in flight it cannot be made, and says which run", async () => {
    const chosen = vi.fn();
    render(section({ counts: COUNTS, preview: CONTENT, syncRunning: true, onMonitorAlso: chosen }));

    const choice = screen.getByRole<HTMLButtonElement>("switch", {
      name: (name) => name.startsWith(SYNC_ALSO_MONITOR) && name.endsWith(SYNC_ALREADY_RUNNING),
    });
    expect(choice.disabled).toBe(true);

    await userEvent.click(choice);
    expect(chosen).not.toHaveBeenCalled();
  });
});

describe("the choice to link what each scan adds", () => {
  test("it shows the stored choice, and flipping it reports the new state and sends nothing", async () => {
    const chosen = vi.fn();
    render(section({ linkAfterScan: true, onLinkAfterScan: chosen }));

    const choice = screen.getByRole<HTMLButtonElement>("switch", { name: SYNC_LINK_AFTER_SCAN });
    expect(choice.getAttribute("aria-checked")).toBe("true");
    expect(screen.getByText(SYNC_LINK_AFTER_SCAN_HELPER)).toBeDefined();

    await userEvent.click(choice);

    expect(chosen).toHaveBeenCalledExactlyOnceWith(false);
    expect(hostCalls).toEqual([]);
  });

  test("before the settings have arrived it cannot be changed, and says why", async () => {
    const chosen = vi.fn();
    render(
      section({
        linkAfterScan: null,
        sharedReason: "The settings are still being read.",
        onLinkAfterScan: chosen,
      }),
    );

    const choice = screen.getByRole<HTMLButtonElement>("switch", {
      name: (name) =>
        name.startsWith(SYNC_LINK_AFTER_SCAN) &&
        name.endsWith("The settings are still being read."),
    });
    expect(choice.disabled).toBe(true);

    await userEvent.click(choice);
    expect(chosen).not.toHaveBeenCalled();
  });
});

describe("the sync control states one reason at a time", () => {
  test("the page's own reason wins over every other one in force", () => {
    render(
      section({
        counts: null,
        sharedReason: PAGE_COULD_NOT_READ_THE_CONNECTION,
        syncRunning: true,
      }),
    );

    expect(reasonsStated()).toEqual([PAGE_COULD_NOT_READ_THE_CONNECTION]);
    expect(syncButton().disabled).toBe(true);
  });

  test("the enqueue in flight leaves the control disabled and says so", () => {
    render(section({ counts: COUNTS, preview: CONTENT, starting: true }));

    expect(reasonsStated()).toEqual([SYNC_IS_STARTING]);
    expect(syncButton().disabled).toBe(true);
  });

  test("a count in flight leaves the control disabled and says so", () => {
    render(section({ counts: COUNTS, preview: CONTENT, counting: true }));

    expect(reasonsStated()).toEqual([SYNC_IS_COUNTING]);
    expect(syncButton().disabled).toBe(true);
  });

  test("a refused enqueue leaves it pressable, with the refusal beneath it", () => {
    render(section({ counts: COUNTS, preview: CONTENT, refused: true }));

    expect(syncButton().disabled).toBe(false);
    expect(reasonsStated()).toEqual([]);
    expect(screen.getByText(RUN_WAS_NOT_STARTED)).toBeDefined();
  });
});

describe("the confirmation in front of the run", () => {
  test("it cannot be opened with no counts held", async () => {
    render(section({ counts: null }));

    await userEvent.click(syncButton());

    expect(screen.queryByRole("dialog")).toBeNull();
  });

  test("pressing sync opens it, names the figures, and enqueues nothing yet", async () => {
    const started = vi.fn();
    render(section({ counts: COUNTS, preview: CONTENT, onSync: started }));

    await userEvent.click(syncButton());

    const opened = confirmDialog();
    expect(opened.textContent).toContain(
      "Adds 5,898 new scenes to Whisparr and links your files to them",
    );
    expect(opened.textContent).toContain("skipping 1,648 it can't identify");
    expect(opened.textContent).toContain("downloads nothing.");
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

    expect(confirmDialog().textContent).toContain("Each is marked monitored.");
    expect(confirmDialog().textContent).toContain(SYNC_MONITORED_MAY_UPGRADE);
  });
});

describe("after the press the section says the run started, and nothing else", () => {
  test("one line, and no result, percentage or progress element", () => {
    const { container } = render(
      section({ counts: COUNTS, preview: CONTENT, started: true, syncRunning: true }),
    );

    expect(screen.getByText(SYNC_RUNS_IN_THE_JOB_DRAWER)).toBeDefined();
    expect(reasonsStated()).toEqual([SYNC_ALREADY_RUNNING]);

    // No count of what the run achieved, in any of the shapes one could take.
    const shown = container.textContent;
    expect(shown).not.toMatch(/\d+\s*%/);
    expect(shown).not.toMatch(/[\d,]+ of [\d,]+/);
    expect(shown).not.toContain("succeeded");
    expect(container.querySelector("progress")).toBeNull();
    expect(screen.queryByRole("progressbar")).toBeNull();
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
    expect(screen.queryByText(SYNC_RUNS_IN_THE_JOB_DRAWER)).toBeNull();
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

    expect(await screen.findByText(SYNC_COUNTS_AGAIN_WHEN_IT_ENDS)).toBeDefined();
    expect(screen.queryByText(SYNC_COUNT_DID_NOT_FINISH)).toBeNull();
  });

  test("the card says when the library was last synced", async () => {
    onRoute("GET", PREVIEW, {
      ...HELD_COUNTS,
      lastSyncedAt: new Date(Date.now() - 3.5 * 60 * 60_000).toISOString(),
    });
    await renderPage();

    expect(await screen.findByText("Last synced 3 hours ago.")).toBeDefined();
  });

  test("an accepted run says it started until the run stops, then reads the counts again", async () => {
    const user = fakeClock();
    onRoute("GET", PREVIEW, HELD_COUNTS);
    await renderPage();

    onRoute("POST", RUN, { jobId: "run-1", refusal: "none" } satisfies SyncEnqueued);
    onRoute("GET", "job-status/run-1", { id: "run-1", status: "running" });
    await confirmSync(user);

    expect(await screen.findByText(SYNC_RUNS_IN_THE_JOB_DRAWER)).toBeDefined();
    expect(callsTo("POST", RUN)[0]?.body).toEqual({ alsoMonitor: false });
    await waitFor(() => {
      expect(callsTo("GET", PREVIEW)).toHaveLength(2);
    });

    onRoute("GET", "job-status/run-1", { id: "run-1", status: "completed" });
    await advance(10_000);

    await waitFor(() => {
      expect(screen.queryByText(SYNC_RUNS_IN_THE_JOB_DRAWER)).toBeNull();
    });
    await waitFor(() => {
      expect(callsTo("GET", PREVIEW)).toHaveLength(3);
    });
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

  test("the four count rows carry their labels in order", () => {
    render(section({ counts: COUNTS, preview: CONTENT }));

    expect(countRows().map((row) => row.label)).toEqual([
      SYNC_NOT_YET_IN_WHISPARR,
      SYNC_ALREADY_IN_WHISPARR,
      SYNC_NO_FILE_RECORDED,
      SKIPPED_LABEL,
    ]);
  });
});

test("the section asks for one accent control, and it is the one that syncs", () => {
  render(section({ counts: COUNTS, preview: CONTENT }));

  const buttons = screen.getAllByRole("button");
  expect(buttons.length, "the section offers nothing to press").toBeGreaterThan(1);
  // A checked switch also draws in accent, but it carries the switch role and is not among these.
  const accent = buttons.filter((button) => button.classList.contains("bg-accent"));
  expect(accent, "the section asks for more than one accent control").toHaveLength(1);
  expect(accent[0].textContent).toContain(SYNC_LIBRARY);
});

test("a hairline closes the counts off from the run they describe", () => {
  render(section({ counts: COUNTS, preview: CONTENT }));

  const divided = syncButton().closest(".border-t");
  expect(divided, "the run is separated from the counts by spacing alone").not.toBeNull();
  expect([...(divided?.classList ?? [])]).toEqual(
    expect.arrayContaining(["border-t", "border-border"]),
  );
});
