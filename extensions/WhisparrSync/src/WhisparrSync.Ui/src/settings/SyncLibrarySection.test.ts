// @vitest-environment jsdom
import { afterEach, beforeEach, describe, expect, test, vi } from "vitest";
import { createElement, type ReactNode } from "react";
import type { QueryClient } from "@tanstack/react-query";
import { act, cleanup, render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { callsTo, hostCalls, onRoute, resetHost } from "../common/lib/testHost";
import { jsonResponse } from "../common/lib/testResponses";
import { createTestQueryClient, withQueryClient } from "../common/lib/testQueryClient";

import {
  whisparrSyncGetSyncPreviewQueryKey,
  type CallbackView,
  type SyncEnqueued,
  type SyncPreviewRead,
  type SyncPreviewView,
  type WhisparrSyncSettingsView,
} from "../wire";
import {
  ACTION_REFRESH,
  MONITOR_ALL_DOWNLOADS_NOTHING_BY_ITSELF,
  RUN_WAS_NOT_STARTED,
} from "../common/ui/copy";
import {
  CONNECT_NOT_CONFIGURED,
  minutesAgo,
  SYNC_ALREADY_IN_WHISPARR,
  SYNC_ALREADY_RUNNING,
  SYNC_ALSO_MONITOR,
  SYNC_IS_STARTING,
  SYNC_LIBRARY,
  SYNC_NO_FILE_RECORDED,
  SYNC_NEEDS_A_COUNT_FIRST,
  SYNC_NOTHING_LEFT_TO_SYNC,
  SYNC_RUNS_IN_THE_JOB_DRAWER,
  SYNC_COUNT,
  SYNC_COUNTING,
  SYNC_COUNT_DID_NOT_FINISH,
  SYNC_IS_COUNTING,
  SYNC_NOTHING_COUNTED_YET,
  SYNC_NOT_YET_IN_WHISPARR,
  SYNC_REGISTERS_THE_SCENES_YOU_OWN,
} from "./settingsCopy";
import type { AsyncRegionState } from "../common/ui/asyncRegionLogic";

vi.mock("@cove-extensions/ui-shared", async () => {
  const { createElement: h } = await import("react");
  // Real components unless stubbed below: the page draws more than this section, and whether a
  // press on the real Toggle can act rests on the native attribute it carries.
  const shared = await vi.importActual<typeof import("@cove-extensions/ui-shared")>(
    "@cove-extensions/ui-shared",
  );
  return {
    ...shared,
    SectionCard: (props: { title?: string; description?: string; children: ReactNode }) =>
      h(
        "section",
        null,
        h("h2", null, props.title),
        h("p", null, props.description),
        props.children,
      ),
    StatusText: (props: { children: ReactNode }) => h("span", null, props.children),
    Spinner: () => h("span", { role: "status", "aria-label": "spinner" }),
    // The variant is rendered because the section's claim is which control it asks for in accent.
    Button: (props: {
      children: ReactNode;
      disabled?: boolean;
      variant?: string;
      onClick: () => void;
    }) =>
      h(
        "button",
        {
          disabled: props.disabled,
          onClick: props.onClick,
          "data-variant": props.variant ?? "primary",
        },
        props.children,
      ),
  };
});

vi.mock("@cove/runtime/components", () => ({
  ConfirmDialog: ({
    title,
    message,
    confirmLabel,
    onConfirm,
    onCancel,
  }: {
    title: string;
    message: string;
    confirmLabel: string;
    onConfirm: () => void;
    onCancel: () => void;
  }) =>
    createElement("div", { role: "dialog", "aria-label": title }, [
      createElement("p", { key: "message" }, message),
      createElement("button", { key: "confirm", type: "button", onClick: onConfirm }, confirmLabel),
      createElement("button", { key: "cancel", type: "button", onClick: onCancel }, "Cancel"),
    ]),
}));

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
};

// Copied from the page, so a sentence composed with the wrong source reads differently here.
const SKIPPED_LABEL = "Skipped, no StashDB link";
const SKIPPED_REASON =
  "Your Whisparr adds scenes only by StashDB, so a scene with no StashDB link in Cove is skipped. Link more of your library to StashDB and count again.";

const NO_COUNTS: SyncPreviewRead = { view: null, refusal: "none", syncRunning: false };
const HELD_COUNTS: SyncPreviewRead = { view: COUNTS, refusal: "none", syncRunning: false };

function section(overrides: {
  counts?: SyncPreviewView | null;
  preview?: AsyncRegionState;
  counting?: boolean;
  onCount?: () => void;
  sharedReason?: string | null;
  noConnection?: boolean;
  syncRunning?: boolean;
  starting?: boolean;
  started?: boolean;
  refused?: boolean;
  monitorAlso?: boolean;
  onMonitorAlso?: (checked: boolean) => void;
  onSync?: () => void;
}) {
  return createElement(SyncLibrarySection, {
    counts: overrides.counts ?? null,
    preview: overrides.preview ?? { status: "empty", outage: false },
    counting: overrides.counting ?? false,
    now: NOW,
    onCount: overrides.onCount ?? (() => undefined),
    sharedReason: overrides.sharedReason ?? null,
    noConnection: overrides.noConnection ?? false,
    syncRunning: overrides.syncRunning ?? false,
    starting: overrides.starting ?? false,
    started: overrides.started ?? false,
    refused: overrides.refused ?? false,
    monitorAlso: overrides.monitorAlso ?? false,
    onMonitorAlso: overrides.onMonitorAlso ?? (() => undefined),
    onSync: overrides.onSync ?? (() => undefined),
  });
}

const STORED_SETTINGS: WhisparrSyncSettingsView = {
  upgradeBehavior: "add",
  connection: {
    address: "http://whisparr:6969",
    keyIsSet: true,
    recordedVersion: null,
    versionVerifiedAtUtc: null,
    lastReachableAtUtc: null,
  },
};

// The section as the host mounts it: inside the settings page, with the page's other reads answered.
async function renderPage(): Promise<QueryClient> {
  onRoute("GET", "settings", STORED_SETTINGS);
  onRoute("GET", "callback/status", {
    status: "notRegistered",
    copyableAddress: "http://cove:5073/api/extensions/whisparrsync/callback?s=secret",
    registeredAddress: "",
    lastEventSecretPosition: null,
    missingSetting: null,
    refusal: null,
    registrationIsSafe: true,
  } satisfies CallbackView);
  onRoute("GET", "addressing/folder-mappings", { roots: [] });
  onRoute("GET", "import/banner", { roots: [], recordsContained: 0, lastContainedAtUtc: null });
  const client = createTestQueryClient();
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

function spinners(): HTMLElement[] {
  return screen.queryAllByRole("status", { name: "spinner" });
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

  // A save or a test of the stored connection invalidates the counts, and what the server then holds
  // replaces the failure. The server holds no counts here, because held counts would draw over a
  // failure whether or not it was cleared.
  test("a failed count gives way to what the server holds once the counts are read again", async () => {
    onRoute("GET", PREVIEW, NO_COUNTS);
    const client = await renderPage();

    onRoute("POST", PREVIEW, { jobId: null, refusal: "noInstanceConnected" });
    await userEvent.click(countButton());
    expect(await screen.findByText(SYNC_COUNT_DID_NOT_FINISH)).toBeDefined();

    await act(() => client.invalidateQueries({ queryKey: whisparrSyncGetSyncPreviewQueryKey() }));

    expect(callsTo("GET", PREVIEW)).toHaveLength(2);
    expect(await screen.findByText(SYNC_NOTHING_COUNTED_YET)).toBeDefined();
    expect(screen.queryByText(SYNC_COUNT_DID_NOT_FINISH)).toBeNull();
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
  CONNECT_NOT_CONFIGURED,
  SYNC_ALREADY_RUNNING,
  SYNC_IS_STARTING,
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

    expect(screen.getByRole("switch").getAttribute("aria-checked")).toBe("false");
    expect(hostCalls).toEqual([]);
  });

  test("flipping it reports the new state and issues no request", async () => {
    const chosen = vi.fn();
    render(section({ counts: COUNTS, preview: CONTENT, onMonitorAlso: chosen }));

    await userEvent.click(screen.getByRole("switch"));

    expect(chosen).toHaveBeenCalledExactlyOnceWith(true);
    expect(hostCalls).toEqual([]);
  });

  test("it names itself and states what monitoring does not do by itself", () => {
    render(section({ counts: COUNTS, preview: CONTENT }));

    const choice = screen.getByRole<HTMLButtonElement>("switch", { name: SYNC_ALSO_MONITOR });
    expect(choice.disabled).toBe(false);
    expect(choice.getAttribute("aria-checked")).toBe("false");
    expect(screen.getByText(MONITOR_ALL_DOWNLOADS_NOTHING_BY_ITSELF)).toBeDefined();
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

describe("the sync control states one reason at a time", () => {
  test("the page's own reason wins over every other one in force", () => {
    render(
      section({
        counts: null,
        sharedReason: PAGE_COULD_NOT_READ_THE_CONNECTION,
        noConnection: true,
        syncRunning: true,
      }),
    );

    expect(reasonsStated()).toEqual([PAGE_COULD_NOT_READ_THE_CONNECTION]);
    expect(syncButton().disabled).toBe(true);
  });

  test("the missing connection wins over a run in flight", () => {
    render(section({ counts: COUNTS, preview: CONTENT, noConnection: true, syncRunning: true }));

    expect(reasonsStated()).toEqual([CONNECT_NOT_CONFIGURED]);
  });

  test("the run in flight wins over the enqueue in flight", () => {
    render(section({ counts: COUNTS, preview: CONTENT, syncRunning: true, starting: true }));

    expect(reasonsStated()).toEqual([SYNC_ALREADY_RUNNING]);
  });

  test("the enqueue in flight leaves the control disabled and says so", () => {
    render(section({ counts: COUNTS, preview: CONTENT, starting: true }));

    expect(reasonsStated()).toEqual([SYNC_IS_STARTING]);
    expect(syncButton().disabled).toBe(true);
  });

  test("the absent count wins over there being nothing left", () => {
    render(section({ counts: null }));

    expect(reasonsStated()).toEqual([SYNC_NEEDS_A_COUNT_FIRST]);
  });

  test("a fully held library Whisparr records every file for states only that there is nothing left", () => {
    render(
      section({ counts: { ...COUNTS, notYetThere: 0, alreadyThere: 5898 }, preview: CONTENT }),
    );

    expect(reasonsStated()).toEqual([SYNC_NOTHING_LEFT_TO_SYNC]);
  });

  // The state a reader reaches on a first run: every entry registered, and the files still to hand
  // over because the instance had no entry to record them against when the run reached them.
  test("a fully held library with files still to hand over is pressable", () => {
    render(
      section({
        counts: { ...COUNTS, notYetThere: 0, alreadyThere: 5898, withNoFileRecorded: 7 },
        preview: CONTENT,
      }),
    );

    expect(reasonsStated()).toEqual([]);
    expect(syncButton().disabled).toBe(false);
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
    expect(opened.textContent).toContain("Offers 5,898 scenes to Whisparr");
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
    expect(confirmDialog().textContent).toContain(MONITOR_ALL_DOWNLOADS_NOTHING_BY_ITSELF);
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
  // Keyed on the shared control's variant, so the switch the toggle draws is not counted as one.
  const accent = buttons.filter(
    (button) => button.dataset.variant !== undefined && button.dataset.variant !== "ghost",
  );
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
