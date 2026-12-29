// @vitest-environment jsdom
import { test, expect, vi, beforeEach } from "vitest";
import { createElement } from "react";
import { renderHook, act } from "@testing-library/react";
import { QueryClientProvider } from "@tanstack/react-query";

import { createTestQueryClient } from "@cove-extensions/ui-shared/testQueryClient";

import { useRenameLibrary } from "./useRenameLibrary";
import { JOB_STALL_BUDGET_MS } from "./jobFollowLogic";
import { LAST_BATCH_KEY } from "./useLastBatch";
import type { LibraryRenameEnqueued, LibraryRenameSummaryView, RenamerJobStatus } from "../wire";
import { callsTo, errorAnswer, hostCalls, onRoute, truncatedAnswer } from "../common/lib/testHost";

const JOB = "job-status/job-under-test";
const COUNTS = "last-library-rename/run-under-test";

function job(over: Partial<RenamerJobStatus> = {}): RenamerJobStatus {
  return {
    id: "job-under-test",
    status: "running",
    // Never moves, so the job counts as silent.
    progress: 0.25,
    subTask: null,
    error: null,
    etaSeconds: null,
    ...over,
  };
}

// Several read intervals.
const A_FEW_READS_MS = 10_000;

const SUMMARY: LibraryRenameSummaryView = {
  renamed: 3,
  skipped: 1,
  failed: 0,
  stoppedForSpace: [],
  completedAtUtcTicks: 0,
  kinds: ["video"],
};

// Cove's client outlives the page. The fresh entry goes stale when the undo line is told to read
// again.
function mountHook(queryClient = createTestQueryClient()) {
  queryClient.setQueryDefaults(LAST_BATCH_KEY, { gcTime: Infinity });
  queryClient.setQueryData(LAST_BATCH_KEY, { hasBatch: false });
  const onFinished = vi.fn();

  const hook = renderHook(() => useRenameLibrary(onFinished), {
    wrapper: ({ children }) =>
      createElement(QueryClientProvider, { client: queryClient }, children),
  });

  return {
    onFinished,
    get current() {
      return hook.result.current;
    },
    leave: hook.unmount,
    lastBatchStale: () => queryClient.getQueryState(LAST_BATCH_KEY)?.isInvalidated === true,
  };
}

async function pass(ms: number) {
  await act(() => vi.advanceTimersByTimeAsync(ms));
}

async function startRename(hook: ReturnType<typeof mountHook>) {
  act(() => hook.current.renameLibrary());
  await pass(A_FEW_READS_MS);
}

beforeEach(() => {
  vi.useFakeTimers();
  onRoute("POST", "renamer-library", { jobId: "job-under-test", runId: "run-under-test" });
  onRoute("GET", JOB, job());
});

test("a job that stops reporting progress ends the run instead of being read forever", async () => {
  const hook = mountHook();

  await startRename(hook);
  await pass(JOB_STALL_BUDGET_MS - 2 * A_FEW_READS_MS);
  expect(hook.current.renamingLibrary, "the page gave up before the budget was spent").toBe(true);

  await pass(2 * A_FEW_READS_MS);
  const readsAtSettlement = hostCalls.length;
  // One count cannot show that the reads stopped, so more intervals pass.
  await pass(3 * A_FEW_READS_MS);

  expect(hostCalls, "the job was still read after the run ended").toHaveLength(readsAtSettlement);
  expect(hook.current.renamingLibrary, "the button never came back").toBe(false);
  // The job may still be running, and may have renamed files.
  expect(hook.current.runLibraryFeedback?.kind).toBe("error");
  expect(hook.current.runLibraryFeedback?.text).toContain("Couldn't confirm the rename");
  expect(hook.current.runLibraryFeedback?.text).toContain("stopped reporting progress");
  expect(hook.onFinished).not.toHaveBeenCalled();
  expect(hook.lastBatchStale(), "the undo line was not told to re-read").toBe(true);
});

test("a job that keeps moving is followed past the stall budget", async () => {
  const hook = mountHook();

  await startRename(hook);
  await pass(JOB_STALL_BUDGET_MS - 2 * A_FEW_READS_MS);
  onRoute("GET", JOB, job({ progress: 0.5 }));
  await pass(JOB_STALL_BUDGET_MS - 2 * A_FEW_READS_MS);

  expect(hook.current.renamingLibrary).toBe(true);
  expect(hook.current.renameProgress?.progress).toBe(0.5);
});

test("a short host outage does not end the run", async () => {
  onRoute("GET", JOB, () =>
    callsTo("GET", JOB).length > 10 ? job({ status: "completed" }) : errorAnswer(503),
  );
  onRoute("GET", COUNTS, SUMMARY);
  const hook = mountHook();

  await startRename(hook);
  expect(hook.current.renamingLibrary, "the outage ended the run").toBe(true);
  expect(hook.current.runLibraryFeedback).toBeNull();

  await pass(60_000);

  expect(hook.current.runLibraryFeedback?.text).toBe(
    "Rename finished. 3 files renamed, 1 skipped.",
  );
});

test("a host that never answers again leaves the rename unconfirmed", async () => {
  onRoute("GET", JOB, errorAnswer(503));
  const hook = mountHook();

  await startRename(hook);
  await pass(3 * 60_000);

  expect(hook.current.renamingLibrary).toBe(false);
  expect(hook.current.runLibraryFeedback?.text).toContain("Couldn't confirm the rename");
  expect(hook.current.runLibraryFeedback?.text).toContain("Cove stopped answering");
  expect(hook.lastBatchStale(), "the undo line was not told to re-read").toBe(true);
});

test("a completed job is read once more for its counts and closes the dry run", async () => {
  onRoute("GET", JOB, job({ status: "completed" }));
  onRoute("GET", COUNTS, SUMMARY);
  const hook = mountHook();

  await startRename(hook);

  expect(hook.current.renamingLibrary).toBe(false);
  expect(hook.current.runLibraryFeedback).toEqual({
    kind: "success",
    text: "Rename finished. 3 files renamed, 1 skipped.",
    offersUndo: true,
  });
  expect(hook.onFinished).toHaveBeenCalledTimes(1);
  expect(hook.lastBatchStale(), "the undo line was not told to re-read").toBe(true);
  expect(hostCalls.map((call) => `${call.method} ${call.route}`)).toEqual([
    "POST renamer-library",
    "GET job-status/job-under-test",
    "GET last-library-rename/run-under-test",
  ]);
});

test("a run survives leaving the page, and its ending is shown once", async () => {
  const queryClient = createTestQueryClient();
  onRoute("GET", COUNTS, SUMMARY);
  const first = mountHook(queryClient);
  await startRename(first);
  first.leave();
  await pass(60 * 60_000);

  const second = mountHook(queryClient);
  await pass(A_FEW_READS_MS);
  expect(second.current.renamingLibrary, "the page forgot its running rename").toBe(true);
  expect(second.current.renameProgress?.progress).toBe(0.25);
  second.leave();
  onRoute("GET", JOB, job({ status: "completed" }));

  const third = mountHook(queryClient);
  await pass(A_FEW_READS_MS);
  expect(third.current.renamingLibrary).toBe(false);
  expect(third.current.runLibraryFeedback?.text).toBe(
    "Rename finished. 3 files renamed, 1 skipped.",
  );
  expect(third.lastBatchStale(), "the undo line was not told to re-read").toBe(true);
  third.leave();

  const fourth = mountHook(queryClient);
  await pass(A_FEW_READS_MS);
  expect(fourth.current.runLibraryFeedback).toBeNull();
});

test("a page that returns before the start is answered follows that rename", async () => {
  const queryClient = createTestQueryClient();
  let answer: (enqueued: LibraryRenameEnqueued) => void = vi.fn();
  onRoute(
    "POST",
    "renamer-library",
    () => new Promise<LibraryRenameEnqueued>((resolve) => (answer = resolve)),
  );
  const first = mountHook(queryClient);
  await startRename(first);
  first.leave();

  const second = mountHook(queryClient);
  await pass(A_FEW_READS_MS);
  expect(second.current.renamingLibrary, "the page offered a second rename").toBe(true);

  answer({ jobId: "job-under-test", runId: "run-under-test" });
  await pass(A_FEW_READS_MS);
  expect(second.current.renamingLibrary).toBe(true);
  expect(second.current.renameProgress?.progress).toBe(0.25);
});

test("a second rename replaces the report of the first", async () => {
  onRoute("GET", JOB, job({ status: "failed" }));
  const hook = mountHook();
  await startRename(hook);
  expect(hook.current.runLibraryFeedback?.kind).toBe("error");

  onRoute("POST", "renamer-library", { jobId: "the-next-job", runId: "the-next-run" });
  onRoute("GET", "job-status/the-next-job", job({ id: "the-next-job" }));
  await startRename(hook);

  expect(hook.current.runLibraryFeedback).toBeNull();
  expect(hook.current.renamingLibrary).toBe(true);
});

test("a completed job whose counts cannot be read still reports the rename as finished", async () => {
  onRoute("GET", JOB, job({ status: "completed" }));
  onRoute("GET", COUNTS, errorAnswer(500, "boom"));
  const hook = mountHook();

  await startRename(hook);

  expect(hook.current.runLibraryFeedback?.kind).toBe("warning");
  expect(hook.lastBatchStale(), "the undo line was not told to re-read").toBe(true);
});

test("a refused rename is the one arm that reports the library as untouched", async () => {
  // The route's only refusal, decided before it enqueues.
  onRoute("POST", "renamer-library", errorAnswer(403, "forbidden"));
  const hook = mountHook();

  await startRename(hook);

  expect(hook.current.runLibraryFeedback?.kind).toBe("error");
  expect(hook.current.runLibraryFeedback?.text).toContain("Nothing was changed");
  expect(hook.current.runLibraryFeedback?.offersUndo).toBe(false);
  expect(hook.lastBatchStale(), "a refused rename still re-read the undo line").toBe(false);
});

// A 500 can follow an accepted job, and an unreadable 202 is an accepted job whose id was lost.
test.each([
  ["a server that failed while enqueueing", errorAnswer(500, "boom")],
  ["an acceptance that would not parse", truncatedAnswer(202)],
])("a rename lost to %s never claims the library is untouched", async (_case, enqueue) => {
  onRoute("POST", "renamer-library", enqueue);
  const hook = mountHook();

  await startRename(hook);

  expect(hook.current.runLibraryFeedback?.kind).toBe("error");
  expect(hook.current.runLibraryFeedback?.text).not.toContain("Nothing was changed");
  expect(hook.current.runLibraryFeedback?.text).toContain("Some files may already be renamed");
  expect(hook.current.runLibraryFeedback?.offersUndo).toBe(false);
  expect(hook.lastBatchStale(), "the undo line was not told to re-read").toBe(true);
});

// Both endings can leave renamed files that an undo would move back.
test.each(["failed", "cancelled"] as const)(
  "a job that ends %s after it started is reported as a rename that stopped part-way",
  async (status) => {
    onRoute("GET", JOB, job({ status }));
    const hook = mountHook();

    await startRename(hook);

    expect(hook.current.runLibraryFeedback?.kind).toBe("error");
    expect(hook.current.runLibraryFeedback?.text).toContain(
      "The rename stopped before it finished",
    );
    expect(hook.current.runLibraryFeedback?.offersUndo).toBe(true);
    expect(hook.lastBatchStale(), "the undo line was not told to re-read").toBe(true);
  },
);
