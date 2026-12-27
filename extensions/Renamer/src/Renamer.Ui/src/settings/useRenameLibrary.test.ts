// @vitest-environment jsdom
// How a whole-library rename ends on screen, over a scripted job-status route: the requests stop, the
// button comes back and the banner says which ending it was. The clock is fake.
// Registers the interceptor that turns a failed request into an ApiError carrying its status.
import "../common/lib/wireErrors";

import { test, expect, vi, beforeEach, afterEach } from "vitest";
import { createElement } from "react";
import { renderHook, cleanup, act } from "@testing-library/react";
import { QueryClientProvider } from "@tanstack/react-query";

import { createTestQueryClient } from "@cove-extensions/ui-shared/testQueryClient";

import { useRenameLibrary } from "./useRenameLibrary";
import { JOB_STALL_BUDGET_MS } from "./jobFollowLogic";
import { LAST_BATCH_KEY } from "./useLastBatch";
import type { LibraryRenameEnqueued, LibraryRenameSummaryView, RenamerJobStatus } from "../wire";
import { jsonResponse, unparseableResponse } from "../common/lib/testResponses";

// The stubbed endpoint's script, hoisted so the module factories below can reach it.
interface EndpointScript {
  // Every path the hook requested, in order.
  reads: string[];
  // The job the next rename starts.
  jobId: string;
  // The status every job-status read answers with.
  status: RenamerJobStatus["status"];
  // The progress every job-status read answers with. Held constant to starve the stall clock.
  progress: number;
  // How many of the next job-status reads fail before the route answers again.
  failedReads: number;
  // What /last-library-rename answers with, or null to fail that read.
  summary: LibraryRenameSummaryView | null;
  // What POST /renamer-library answers with, or null to accept the job the other cases poll.
  enqueue: { status: number; body: string } | null;
}

const host = vi.hoisted((): EndpointScript => ({
  reads: [],
  jobId: "job-under-test",
  status: "running",
  progress: 0.25,
  failedReads: 0,
  summary: null,
  enqueue: null,
}));

// The seam is the host's own fetch, which the generated client reaches through the adapter in
// ui-shared's extensionRequest, so what is scripted here is the request the hook really issues.
vi.mock("@cove/runtime/api", () => ({
  extensionFetch: (path: string) => {
    host.reads.push(path);
    if (path.includes("/last-library-rename")) {
      return host.summary === null ? unparseableResponse("boom", 500) : jsonResponse(host.summary);
    }
    if (path.includes("/job-status/")) {
      if (host.failedReads > 0) {
        host.failedReads -= 1;
        return jsonResponse("unavailable", 503);
      }
      return jsonResponse({
        id: host.jobId,
        status: host.status,
        progress: host.progress,
        subTask: null,
        error: null,
        etaSeconds: null,
      } satisfies RenamerJobStatus);
    }
    return host.enqueue === null
      ? jsonResponse({
          jobId: host.jobId,
          runId: "run-under-test",
        } satisfies LibraryRenameEnqueued)
      : unparseableResponse(host.enqueue.body, host.enqueue.status);
  },
}));

// Runs the clock past several reads, so a job that has ended is shown and its counts are read.
const A_FEW_READS_MS = 10_000;

const SUMMARY: LibraryRenameSummaryView = {
  renamed: 3,
  skipped: 1,
  failed: 0,
  stoppedForSpace: [],
  completedAtUtcTicks: 0,
  kinds: ["video"],
};

// The client stands in for the host's, which outlives the page. The cache is seeded with a fresh
// last-batch entry, so "the undo line re-reads after a rename" shows as that entry going stale.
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
  act(() => {
    hook.current.renameLibrary();
  });
  await pass(A_FEW_READS_MS);
}

afterEach(() => {
  cleanup();
  vi.useRealTimers();
});

beforeEach(() => {
  vi.useFakeTimers();
  host.reads.length = 0;
  host.jobId = "job-under-test";
  host.status = "running";
  host.progress = 0.25;
  host.failedReads = 0;
  host.summary = null;
  host.enqueue = null;
});

test("a job that stops reporting progress ends the run instead of being read forever", async () => {
  const hook = mountHook();

  await startRename(hook);
  await pass(JOB_STALL_BUDGET_MS - 2 * A_FEW_READS_MS);
  expect(hook.current.renamingLibrary, "the page gave up before the budget was spent").toBe(true);

  await pass(2 * A_FEW_READS_MS);
  const readsAtSettlement = host.reads.length;
  // One count cannot show that the reads stopped, so let more intervals pass and require it to hold.
  await pass(3 * A_FEW_READS_MS);

  expect(host.reads.length, "the job was still read after the run ended").toBe(readsAtSettlement);
  expect(hook.current.renamingLibrary, "the button never came back").toBe(false);
  // Not a failure of the job: it may already have renamed files and may still be running.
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
  host.progress = 0.5;
  await pass(JOB_STALL_BUDGET_MS - 2 * A_FEW_READS_MS);

  expect(hook.current.renamingLibrary).toBe(true);
  expect(hook.current.renameProgress?.progress).toBe(0.5);
});

test("a short host outage does not end the run", async () => {
  host.failedReads = 10;
  host.summary = SUMMARY;
  const hook = mountHook();

  await startRename(hook);
  expect(hook.current.renamingLibrary, "the outage ended the run").toBe(true);
  expect(hook.current.runLibraryFeedback).toBeNull();

  host.status = "completed";
  await pass(60_000);

  expect(hook.current.runLibraryFeedback?.text).toBe(
    "Rename finished. 3 files renamed, 1 skipped.",
  );
});

test("a host that never answers again leaves the rename unconfirmed", async () => {
  host.failedReads = Number.POSITIVE_INFINITY;
  const hook = mountHook();

  await startRename(hook);
  await pass(3 * 60_000);

  expect(hook.current.renamingLibrary).toBe(false);
  expect(hook.current.runLibraryFeedback?.text).toContain("Couldn't confirm the rename");
  expect(hook.current.runLibraryFeedback?.text).toContain("Cove stopped answering");
  expect(hook.lastBatchStale(), "the undo line was not told to re-read").toBe(true);
});

test("a completed job is read once more for its counts and closes the dry run", async () => {
  host.status = "completed";
  host.summary = SUMMARY;
  const hook = mountHook();

  await startRename(hook);

  expect(hook.current.renamingLibrary).toBe(false);
  expect(hook.current.runLibraryFeedback).toEqual({
    kind: "success",
    text: "Rename finished. 3 files renamed, 1 skipped.",
  });
  expect(hook.onFinished).toHaveBeenCalledTimes(1);
  expect(hook.lastBatchStale(), "the undo line was not told to re-read").toBe(true);
  // The rename POST, exactly one job read, then the job's own counts. No scan runs first. The paths
  // are written out rather than built from the route helper the code under test uses.
  expect(host.reads).toEqual([
    "/api/extensions/com.alextomas955.renamer/renamer-library",
    "/api/extensions/com.alextomas955.renamer/job-status/job-under-test",
    "/api/extensions/com.alextomas955.renamer/last-library-rename/run-under-test",
  ]);
});

test("a run survives leaving the page, and its ending is shown once", async () => {
  const queryClient = createTestQueryClient();
  host.summary = SUMMARY;
  const first = mountHook(queryClient);
  await startRename(first);
  first.leave();
  await pass(60 * 60_000);

  const second = mountHook(queryClient);
  await pass(A_FEW_READS_MS);
  expect(second.current.renamingLibrary, "the page forgot its running rename").toBe(true);
  expect(second.current.renameProgress?.progress).toBe(0.25);
  second.leave();
  host.status = "completed";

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

test("a second rename replaces the report of the first", async () => {
  host.status = "failed";
  const hook = mountHook();
  await startRename(hook);
  expect(hook.current.runLibraryFeedback?.kind).toBe("error");

  host.jobId = "the-next-job";
  host.status = "running";
  await startRename(hook);

  expect(hook.current.runLibraryFeedback).toBeNull();
  expect(hook.current.renamingLibrary).toBe(true);
});

test("a completed job whose counts cannot be read still reports the rename as finished", async () => {
  host.status = "completed";
  const hook = mountHook();

  await startRename(hook);

  // A summary that could not be read is the success builder's own null case, and what it writes is
  // renameLibraryBannerLogic's.
  expect(hook.current.runLibraryFeedback?.kind).toBe("success");
  expect(hook.lastBatchStale(), "the undo line was not told to re-read").toBe(true);
});

test("a refused rename is the one arm that reports the library as untouched", async () => {
  // 403 is the route's only refusal, and it is decided before anything is enqueued.
  host.enqueue = { status: 403, body: "forbidden" };
  const hook = mountHook();

  await startRename(hook);

  expect(hook.current.runLibraryFeedback?.kind).toBe("error");
  expect(hook.current.runLibraryFeedback?.text).toContain("Nothing was changed");
  // And the one arm that starts no re-read. The other arms above show the entry does go stale, so
  // this is not an absence nothing could have produced.
  expect(hook.lastBatchStale(), "a refused rename still re-read the undo line").toBe(false);
});

// Neither of these says the job did not start. A 500 can follow an accepted job, and a 202 whose
// body would not parse is a job that was accepted and whose id was lost.
test.each([
  ["a server that failed while enqueueing", { status: 500, body: "boom" }],
  ["an acceptance that would not parse", { status: 202, body: "{ not json" }],
])("a rename lost to %s never claims the library is untouched", async (_case, enqueue) => {
  host.enqueue = enqueue;
  const hook = mountHook();

  await startRename(hook);

  expect(hook.current.runLibraryFeedback?.kind).toBe("error");
  expect(hook.current.runLibraryFeedback?.text).not.toContain("Nothing was changed");
  expect(hook.current.runLibraryFeedback?.text).toContain("Some files may already be renamed");
  expect(hook.lastBatchStale(), "the undo line was not told to re-read").toBe(true);
});

// A library rename journals each file as it moves and the journal is flushed as the run unwinds, so
// both endings leave rows an undo would act on.
test.each(["failed", "cancelled"] as const)(
  "a job that ends %s after it started is reported as a rename that stopped part-way",
  async (status) => {
    host.status = status;
    const hook = mountHook();

    await startRename(hook);

    // The started branch of the error builder, not the refused one: which of the two ran is the
    // hook's decision, and what each says is renameLibraryBannerLogic's.
    expect(hook.current.runLibraryFeedback?.kind).toBe("error");
    expect(hook.current.runLibraryFeedback?.text).toContain(
      "The rename stopped before it finished",
    );
    expect(hook.lastBatchStale(), "the undo line was not told to re-read").toBe(true);
  },
);
