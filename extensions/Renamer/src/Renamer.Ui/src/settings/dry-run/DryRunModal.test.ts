// @vitest-environment jsdom
// The row walk follows a page that carried no rows. `/scan-rows` answers with a scripted sequence in
// which a zero-row page carries a live cursor, and the test reads the footer, where a user learns
// whether the walk is finished.
//
// The clock is fake throughout. Each wait is `vi.waitFor`, which moves that clock: Testing Library's
// own `findBy*` detects a fake clock only under Jest, so here it would wait on a clock nothing
// advances.
import { test, expect, vi, beforeEach } from "vitest";
import { createElement } from "react";
import { render, screen, act } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { createTestQueryClient, withQueryClient } from "@cove-extensions/ui-shared/testQueryClient";

import { DryRunModal } from "./DryRunModal";
import { type RenamerOptions } from "../options";
import { someOptions } from "../testOptions";
import type { RenamerJobStatus, ScanRow, ScanRowsPage, ScanSummaryView } from "../../wire";
import { callsTo, errorAnswer, neverAnswers, onRoute } from "../../common/lib/testHost";
import { useRenameLibrary } from "../useRenameLibrary";

const SCAN = { jobId: "scan-under-test", runId: "run-under-test" };

// Past this the endpoint never answers, so a runaway walk fails a count instead of hanging.
const READ_CAP = 40;

const rowRequests = () => callsTo("POST", "scan-rows");

// Answers the row reads with `pages` in order, and then with the last one again. A `null` page fails.
function servePages(...pages: (ScanRowsPage | null)[]): void {
  onRoute("POST", "scan-rows", () => {
    const read = rowRequests().length;
    if (read > READ_CAP) return neverAnswers();
    return pages[Math.min(read, pages.length) - 1] ?? errorAnswer(500, "boom");
  });
}

function serveScanJob(over: Partial<RenamerJobStatus> = {}): void {
  onRoute("GET", "job-status/scan-under-test", jobStatus(over));
}

// The footer a finished walk leaves: no running count, and no "loaded" clause.
const WALK_FINISHED = /^All \d+ rows, in scan order$/;

function row(fileId: number): ScanRow {
  return {
    kind: "video",
    entityId: fileId,
    fileId,
    oldFullPath: `/media/raw-${fileId}.mkv`,
    newFullPath: `/media/Sorted/Clip ${fileId}.mkv`,
    status: "rename",
    bucket: "willChange",
    reason: null,
    suffixed: false,
    sanitized: false,
    inFlightPathOverflow: false,
  };
}

// A page that stopped on the server's entity budget rather than at the end of the library.
function budgetStopped(rows: ScanRow[], afterEntityId: number): ScanRowsPage {
  return {
    rows,
    next: { kind: "video", afterEntityId },
    entitiesExamined: 500,
    budgetExhausted: true,
  };
}

// The last page of a walk: no cursor survives it.
function finalPage(rows: ScanRow[]): ScanRowsPage {
  return { rows, next: null, entitiesExamined: 500, budgetExhausted: false };
}

function jobStatus(over: Partial<RenamerJobStatus>): RenamerJobStatus {
  return {
    id: "scan-under-test",
    status: "completed",
    progress: 1,
    subTask: null,
    error: null,
    etaSeconds: null,
    ...over,
  };
}

function summary(): ScanSummaryView {
  return { totalFiles: 7, willChange: 5, attention: 2, noChange: 0 };
}

function mountModal({ dirty = false, strict = false } = {}) {
  // One client for the whole mount: a fresh one per render would give each re-render an empty cache
  // and restart a walk the test has already loaded.
  const queryClient = createTestQueryClient();
  const tree = (props: { options: RenamerOptions; dirty: boolean }) =>
    withQueryClient(
      createElement(DryRunModal, {
        ...props,
        onClose: () => undefined,
        onRenameAll: () => undefined,
        renaming: false,
      }),
      queryClient,
    );

  const { container, rerender } = render(tree({ options: someOptions(), dirty }), {
    reactStrictMode: strict,
  });

  return {
    render: (props: { options: RenamerOptions; dirty: boolean }) => {
      rerender(tree(props));
    },
    queryClient,
    text: () => container.textContent,
    renameButton: () => screen.getByRole<HTMLButtonElement>("button", { name: /^Rename / }),
  };
}

beforeEach(() => {
  vi.useFakeTimers();
  onRoute("POST", "scan-library", SCAN);
  serveScanJob();
  onRoute("GET", "last-scan/run-under-test", summary());
});

// The most reads the script below can need. Two requests reach the endpoint on their own account,
// the walk's primed first page and the continuation's one follow-up, and whichever meets the
// failure ends the walk. A retry loop would pass this count at once.
const MOST_READS_A_FAILING_WALK_NEEDS = 4;

test("the walk follows a page that carried no rows and reaches the end of the library", async () => {
  // The middle page is the whole point: the server's ceiling is a budget on entities examined, so it
  // can answer with nothing at all while more of the library is still readable.
  servePages(
    budgetStopped([], 500),
    budgetStopped([row(1), row(2)], 1000),
    budgetStopped([], 1500),
    finalPage([row(3), row(4), row(5)]),
  );

  const modal = mountModal();
  // The finished footer, which is the unfinished one without its "loaded" clause. The unfinished form
  // is on screen from the first render, so waiting for the shared half alone would return at once.
  await vi.waitFor(() => screen.getByText(WALK_FINISHED));

  expect(modal.text(), "the walk stopped before the end of the library").toContain(
    "All 5 rows, in scan order",
  );
  // The unfinished form and the count it carried are what a walk that stopped early would leave.
  expect(modal.text()).not.toContain("rows loaded");
  expect(modal.text()).not.toContain("items so far");
});

test("each filter states the server's count for it and asks the server for its rows", async () => {
  vi.useRealTimers();
  const user = userEvent.setup();
  servePages(finalPage([row(1)]));

  mountModal();

  expect(await screen.findByRole("button", { name: "All (7)" })).toBeTruthy();
  expect(screen.getByRole("button", { name: "Will change (5)" })).toBeTruthy();
  expect(screen.queryByRole("button", { name: /^No change/ })).toBeNull();
  await user.click(screen.getByRole("button", { name: "Needs attention (2)" }));

  await vi.waitFor(() => {
    expect(rowRequests()).toHaveLength(2);
  });
  expect(rowRequests().map((call) => call.body)).toMatchObject([
    { bucket: null, options: someOptions() },
    { bucket: "attention", options: someOptions() },
  ]);
});

test("a failed page stops the walk instead of reissuing the same request without end", async () => {
  // A zero-row page continues the walk, and then the endpoint fails: that leaves the cursor live with
  // nothing in flight, which is the state a loading-only guard would retry against forever.
  servePages(budgetStopped([], 500), null);

  const modal = mountModal();
  await vi.waitFor(() => screen.getByText(/Couldn.t load more rows/));
  const readsAtRest = rowRequests().length;
  expect(readsAtRest, "the walk kept reissuing a failing request").toBeLessThanOrEqual(
    MOST_READS_A_FAILING_WALK_NEEDS,
  );

  // One count cannot show that a walk stopped: a live one and a stopped one look alike at an instant,
  // so let several more settle periods pass and require the count not to move. A duration, not a
  // condition: the assertion is that nothing happens while it elapses. Inside `act`, so a render a
  // resumed walk would need lands within the window rather than after the assertion.
  await act(async () => {
    await vi.advanceTimersByTimeAsync(1_000);
  });
  expect(rowRequests(), "the walk resumed on its own after the failure").toHaveLength(readsAtRest);
  expect(modal.text()).toContain("Couldn't load more rows");
});

test("a dry run of unsaved settings will not start the rename", async () => {
  // The scan previews what is on screen; the rename runs what is saved. With a kind excluded but not
  // saved, renaming from here would move files these rows never listed.
  servePages(finalPage([row(1), row(2)]));

  const modal = mountModal({ dirty: true });
  await vi.waitFor(() => screen.getByText(WALK_FINISHED));

  expect(modal.renameButton().disabled).toBe(true);
  expect(modal.text()).toContain("Previewing unsaved settings. Renaming uses the saved ones.");
});

test("a dry run of saved settings starts the rename", async () => {
  servePages(finalPage([row(1), row(2)]));

  const modal = mountModal();
  await vi.waitFor(() => screen.getByText(WALK_FINISHED));

  expect(modal.renameButton().disabled).toBe(false);
  expect(modal.text()).not.toContain("Previewing unsaved settings");
});

test("discarding the edits behind the modal does not make its stale rows renamable", async () => {
  // Discard clears `dirty` and puts the saved settings back, while these rows still describe the
  // ones that were discarded. Reading `dirty` alone, the button would turn itself on.
  servePages(finalPage([row(1), row(2)]));

  const modal = mountModal({ dirty: true });
  await vi.waitFor(() => screen.getByText(WALK_FINISHED));
  expect(modal.renameButton().disabled).toBe(true);

  modal.render({ options: { ...someOptions(), filenameTemplate: "$title" }, dirty: false });
  await vi.waitFor(() => screen.getByText(/changed after these rows were scanned/));

  expect(modal.renameButton().disabled).toBe(true);
  expect(modal.text()).toContain("changed after these rows were scanned");
});

test("a scan whose figures a later scan replaced says so instead of showing another scan's", async () => {
  // The store keeps one scan's figures, served to the caller that ran it. This run's id no longer
  // matches what it holds, which is what the server answers 404 for.
  onRoute("POST", "scan-library", { ...SCAN, runId: "a-replaced-run" });
  onRoute("GET", "last-scan/a-replaced-run", errorAnswer(404));
  servePages(finalPage([row(1), row(2)]));

  const modal = mountModal();
  await vi.waitFor(() => screen.getByText(/replaced yours/));

  expect(modal.text()).toContain("Run the dry run again.");
});

test("the running scan shows its progress, which never goes back", async () => {
  serveScanJob({ status: "running", progress: 0.42, subTask: "Reading videos", etaSeconds: 40 });
  const modal = mountModal();
  const bar = () => screen.getByRole("progressbar").getAttribute("aria-valuenow");
  await vi.waitFor(() => screen.getByText("Reading videos"));
  expect(bar()).toBe("42");
  expect(modal.text()).toContain("~40s left");

  serveScanJob({ status: "running", progress: 0.3 });
  await act(() => vi.advanceTimersByTimeAsync(1_500));
  expect(bar()).toBe("42");

  serveScanJob({ status: "running", progress: 0.99 });
  await vi.waitFor(() => screen.getByText("Finalizing…"));
});

test("a scan that failed says why and shows no counts", async () => {
  serveScanJob({ status: "failed", error: "disk full" });

  const modal = mountModal();

  await vi.waitFor(() => screen.getByText(/Couldn.t scan your library: disk full/));
  expect(modal.renameButton().disabled).toBe(true);
});

test("one open dialog starts one scan, also when Cove refreshes its data", async () => {
  servePages(finalPage([row(1), row(2)]));
  const modal = mountModal({ strict: true });
  await vi.waitFor(() => screen.getByText(WALK_FINISHED));

  // What Cove does each time a job finishes, and this scan is a job.
  await act(async () => {
    await modal.queryClient.invalidateQueries();
    await vi.advanceTimersByTimeAsync(1_000);
  });

  expect(callsTo("POST", "scan-library")).toHaveLength(1);
});

// The modal over the hook that the panel takes its rename from.
function ModalOverItsRename({ onClose }: Readonly<{ onClose: () => void }>) {
  const { renamingLibrary, renameProgress, renameLibrary } = useRenameLibrary(onClose);
  return createElement(DryRunModal, {
    options: someOptions(),
    dirty: false,
    onClose,
    onRenameAll: renameLibrary,
    renaming: renamingLibrary,
    renameProgress,
  });
}

test("the dialog cannot be closed while its rename runs, and one Escape closes it once that failed", async () => {
  vi.useRealTimers();
  const user = userEvent.setup();
  const onClose = vi.fn();
  const enqueue = Promise.withResolvers<ReturnType<typeof errorAnswer>>();
  onRoute("POST", "renamer-library", () => enqueue.promise);
  servePages(finalPage([row(1)]));
  render(withQueryClient(createElement(ModalOverItsRename, { onClose }), createTestQueryClient()));

  await user.click(await screen.findByRole("button", { name: "Rename 5 files" }));
  const close = screen.getByRole<HTMLButtonElement>("button", { name: "Close" });
  expect(close.disabled).toBe(true);
  await user.keyboard("{Escape}");
  expect(onClose).not.toHaveBeenCalled();

  enqueue.resolve(errorAnswer(500, "induced failure"));
  await vi.waitFor(() => {
    expect(close.disabled).toBe(false);
  });
  await user.keyboard("{Escape}");
  expect(onClose).toHaveBeenCalledTimes(1);
});
