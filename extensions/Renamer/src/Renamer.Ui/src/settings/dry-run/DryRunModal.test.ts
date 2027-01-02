// @vitest-environment jsdom
// The clock is fake, so every wait is `vi.waitFor`, which moves it. Testing Library's `findBy*`
// moves a fake clock only under Jest.
import { test, expect, vi, beforeEach, onTestFinished } from "vitest";
import { createElement } from "react";
import { render, screen, act } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { createTestQueryClient, withQueryClient } from "@cove-extensions/ui-shared/testQueryClient";

import { DryRunModal } from "./DryRunModal";
import { type RenamerOptions } from "../options";
import { someOptions } from "../testOptions";
import type { ScanRow, ScanRowsPage, ScanSummaryView } from "../../wire";
import { callsTo, errorAnswer, neverAnswers, onRoute } from "../../common/lib/testHost";
import type { FollowedJob } from "../jobReading";
import { useRenameLibrary } from "../useRenameLibrary";

const SCAN = { jobId: "scan-under-test", runId: "run-under-test" };

// A walk that never stops then fails a count and does not hang.
const READ_CAP = 40;

const rowRequests = () => callsTo("POST", "scan-rows");

// The last page repeats. A `null` page fails.
function servePages(...pages: (ScanRowsPage | null)[]): void {
  onRoute("POST", "scan-rows", () => {
    const read = rowRequests().length;
    if (read > READ_CAP) return neverAnswers();
    return pages[Math.min(read, pages.length) - 1] ?? errorAnswer(500, "boom");
  });
}

function serveScanJob(over: Partial<FollowedJob> = {}): void {
  onRoute("GET", "/api/jobs/scan-under-test", jobStatus(over));
}

const WALK_FINISHED = /^All \d+ rows$|^1 row$/;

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

// The server stopped at its limit of examined entities, not at the end of the library.
function budgetStopped(rows: ScanRow[], afterEntityId: number): ScanRowsPage {
  return {
    rows,
    next: { kind: "video", afterEntityId },
    entitiesExamined: 500,
  };
}

function finalPage(rows: ScanRow[]): ScanRowsPage {
  return { rows, next: null, entitiesExamined: 500 };
}

function jobStatus(over: Partial<FollowedJob>): FollowedJob {
  return {
    status: "completed",
    progress: 1,
    ...over,
  };
}

function summary(): ScanSummaryView {
  return { totalFiles: 7, willChange: 5, attention: 2, noChange: 0 };
}

function mountModal({ dirty = false, strict = false } = {}) {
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
    render: (props: { options: RenamerOptions; dirty: boolean }) => rerender(tree(props)),
    queryClient,
    text: () => container.textContent,
    renameButton: () => screen.getByRole<HTMLButtonElement>("button", { name: /^Rename / }),
  };
}

const filterNames = () =>
  screen.getAllByRole("button", { name: /\(\d+\)$/ }).map((button) => button.textContent);

beforeEach(() => {
  vi.useFakeTimers();
  onRoute("POST", "scan-library", SCAN);
  serveScanJob();
  onRoute("GET", "last-scan/run-under-test", summary());
});

// The first page, its one follow-up, and some room. A retry loop passes this at once.
const MOST_READS_A_FAILING_WALK_NEEDS = 4;

test("the walk follows a page that carried no rows and reaches the end of the library", async () => {
  // A page can have no rows while more of the library is still unread.
  servePages(
    budgetStopped([], 500),
    budgetStopped([row(1), row(2)], 1000),
    budgetStopped([], 1500),
    finalPage([row(3), row(4), row(5)]),
  );

  const modal = mountModal();
  await vi.waitFor(() => screen.getByText(WALK_FINISHED));

  expect(modal.text(), "the walk stopped before the end of the library").toContain("All 5 rows");
  expect(modal.text()).not.toContain("rows loaded");
  expect(modal.text()).not.toContain("items so far");
});

test("each filter states the server's count for it and asks the server for its rows", async () => {
  vi.useRealTimers();
  const user = userEvent.setup();
  servePages(finalPage([row(1)]));

  mountModal();

  await screen.findByRole("button", { name: "All (7)" });
  // A filter without rows is left out.
  expect(filterNames()).toEqual(["Will change (5)", "Needs attention (2)", "All (7)"]);
  await user.click(screen.getByRole("button", { name: "Needs attention (2)" }));
  await user.click(screen.getByRole("button", { name: "All (7)" }));

  await vi.waitFor(() => expect(rowRequests()).toHaveLength(3));
  expect(rowRequests().map((call) => call.body)).toMatchObject([
    { bucket: "willChange", options: someOptions() },
    { bucket: "attention", options: someOptions() },
    { bucket: null, options: someOptions() },
  ]);
});

test("the dialog opens on the first filter that has rows", async () => {
  onRoute("GET", "last-scan/run-under-test", {
    totalFiles: 3,
    willChange: 0,
    attention: 0,
    noChange: 3,
  });
  servePages(finalPage([row(1), row(2), row(3)]));

  mountModal();
  await vi.waitFor(() => screen.getByText(WALK_FINISHED));

  expect(screen.getByRole("button", { pressed: true }).textContent).toBe("No change (3)");
  expect(rowRequests().map((call) => call.body)).toMatchObject([{ bucket: "noChange" }]);
});

test("a row reads from its current name to its type, with a new name only where the file gets one", async () => {
  // jsdom gives every element no height, and the table then draws no rows.
  vi.spyOn(Element.prototype, "clientHeight", "get").mockReturnValue(400);
  onTestFinished(() => void vi.restoreAllMocks());
  const moved = { ...row(2), newFullPath: "/media/Sorted/raw-2.mkv" };
  const unchanged: ScanRow = {
    ...row(3),
    newFullPath: "/media/raw-3.mkv",
    status: "noOp",
    bucket: "noChange",
  };
  servePages(finalPage([row(1), moved, unchanged]));

  const modal = mountModal();
  await vi.waitFor(() => screen.getByText(WALK_FINISHED));

  expect(modal.text()).toContain(
    [
      "Current name",
      "New name",
      "Destination",
      "Type",
      "raw-1.mkv",
      "Clip 1.mkv",
      "→ /media/Sorted",
      "video",
      "raw-2.mkv",
      "(name unchanged)",
      "→ /media/Sorted",
      "video",
      "raw-3.mkv",
      "No change needed",
      "/media",
      "video",
    ].join(""),
  );
});

test("a row shows its most serious badge, and names the others for a screen reader", async () => {
  vi.spyOn(Element.prototype, "clientHeight", "get").mockReturnValue(400);
  onTestFinished(() => void vi.restoreAllMocks());
  servePages(
    finalPage([{ ...row(1), suffixed: true, sanitized: true, inFlightPathOverflow: true }]),
  );

  const modal = mountModal();
  await vi.waitFor(() => screen.getByText(WALK_FINISHED));

  expect(modal.text()).toContain(
    [
      "Clip 1.mkv",
      "→ /media/Sorted",
      "Too long to copy",
      "+2",
      "Also: Number added. Characters changed.",
      "video",
    ].join(""),
  );
});

test("the rename button gives no number before the scan has counted", async () => {
  serveScanJob({ status: "running", progress: 0.4 });

  const modal = mountModal();
  await vi.waitFor(() => screen.getByRole("progressbar", { name: "Dry run progress" }));

  expect(modal.renameButton().textContent).toBe("Rename files");
  expect(modal.renameButton().disabled).toBe(true);
});

test("a failed page stops the walk instead of reissuing the same request without end", async () => {
  // The failure leaves a live cursor with nothing loading, which a check on loading alone would
  // retry forever.
  servePages(budgetStopped([], 500), null);

  const modal = mountModal();
  await vi.waitFor(() => screen.getByText(/Couldn.t load more rows/));
  const readsAtRest = rowRequests().length;
  expect(readsAtRest, "the walk kept reissuing a failing request").toBeLessThanOrEqual(
    MOST_READS_A_FAILING_WALK_NEEDS,
  );

  // One count cannot show that the walk stopped, so several more intervals pass.
  await act(async () => {
    await vi.advanceTimersByTimeAsync(1_000);
  });
  expect(rowRequests(), "the walk resumed on its own after the failure").toHaveLength(readsAtRest);
  expect(modal.text()).toContain("Couldn't load more rows");
});

test("a dry run of unsaved settings will not start the rename", async () => {
  // The scan shows what is on screen, and the rename uses what is saved.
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
  // Discard clears `dirty`, and the rows still show the discarded settings.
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
  // The server keeps one scan's result, so the id of a replaced run answers 404.
  onRoute("POST", "scan-library", { ...SCAN, runId: "a-replaced-run" });
  onRoute("GET", "last-scan/a-replaced-run", errorAnswer(404));
  servePages(finalPage([row(1), row(2)]));

  const modal = mountModal();
  await vi.waitFor(() => screen.getByText(/replaced its results/));

  expect(modal.text()).toContain(
    "Couldn't finish the dry run: another dry run finished after this one and replaced its results. Close this and run it again.",
  );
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

  await vi.waitFor(() => screen.getByText(/Couldn.t finish the dry run: disk full/));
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
  await vi.waitFor(() => expect(close.disabled).toBe(false));
  await user.keyboard("{Escape}");
  expect(onClose).toHaveBeenCalledTimes(1);
});

test("a dry run that Cove stops answering for does not send the user to check the library", async () => {
  onRoute("GET", "/api/jobs/scan-under-test", errorAnswer(503));
  const modal = mountModal();

  await act(() => vi.advanceTimersByTimeAsync(3 * 60_000));

  expect(modal.text()).toContain("Couldn't finish the dry run: Cove stopped answering. Close this");
});
