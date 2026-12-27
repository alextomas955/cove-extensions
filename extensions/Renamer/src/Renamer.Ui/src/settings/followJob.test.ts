// @vitest-environment jsdom
// When the job is read: how many reads are in flight, how long the gaps are, and when they stop.
import { QueryObserver } from "@tanstack/react-query";
import { afterEach, beforeEach, expect, test, vi } from "vitest";

import { createTestQueryClient } from "@cove-extensions/ui-shared/testQueryClient";
import { errorAnswer, hostCalls, onRoute } from "../common/lib/testHost";
import type { RenamerJobStatus } from "../wire";
import { followJobOptions } from "./followJob";
import { JOB_STALL_BUDGET_MS } from "./jobFollowLogic";

// When each read started, on the fake clock.
const readsAt: number[] = [];

type Answer = RenamerJobStatus | ReturnType<typeof errorAnswer>;

function serveJob(answer: () => Answer | Promise<Answer>): void {
  onRoute("GET", "job-status/j1", () => {
    readsAt.push(Date.now());
    return answer();
  });
}

function job(over: Partial<RenamerJobStatus> = {}): RenamerJobStatus {
  return {
    id: "j1",
    status: "running",
    progress: 0.5,
    subTask: null,
    error: null,
    etaSeconds: null,
    ...over,
  };
}

let stop: () => void = () => undefined;

function follow(jobId: string | null) {
  const observer = new QueryObserver(createTestQueryClient(), followJobOptions(jobId));
  stop = observer.subscribe(() => undefined);
  return observer;
}

beforeEach(() => {
  vi.useFakeTimers({ now: 0 });
  readsAt.length = 0;
});

afterEach(() => {
  stop();
});

test("a read slower than the interval has no second read beside it", async () => {
  serveJob(
    () =>
      new Promise((resolve) => {
        setTimeout(() => {
          resolve(job());
        }, 5000);
      }),
  );
  follow("j1");

  await vi.advanceTimersByTimeAsync(5900);
  expect(readsAt).toHaveLength(1);
  await vi.advanceTimersByTimeAsync(200);
  expect(readsAt).toHaveLength(2);
});

test("a completed job is not read again", async () => {
  serveJob(() => job({ status: "completed", progress: 1 }));
  follow("j1");

  await vi.advanceTimersByTimeAsync(60_000);

  expect(readsAt).toHaveLength(1);
});

test("the reads stop with the page", async () => {
  serveJob(() => job());
  follow("j1");
  await vi.advanceTimersByTimeAsync(2500);
  const reads = readsAt.length;
  expect(reads).toBe(3);

  stop();
  await vi.advanceTimersByTimeAsync(30_000);

  expect(readsAt).toHaveLength(reads);
});

test("no job is no request", async () => {
  follow(null);

  await vi.advanceTimersByTimeAsync(5000);

  expect(hostCalls).toEqual([]);
});

test("failed reads are repeated with growing gaps, and an answer ends the outage", async () => {
  serveJob(() => errorAnswer(503));
  const observer = follow("j1");

  await vi.advanceTimersByTimeAsync(10_500);
  // Two seconds after the first failure, then four at most, so a host that is back is noticed soon.
  expect(readsAt).toEqual([0, 2000, 6000, 10_000]);

  serveJob(() => job());
  await vi.advanceTimersByTimeAsync(4000);
  expect(observer.getCurrentResult().data?.job.status).toBe("running");
  expect(observer.getCurrentResult().failureCount).toBe(0);
});

test("a host that never answers again ends the follow well inside the stall budget", async () => {
  serveJob(() => errorAnswer(503));
  const observer = follow("j1");

  await vi.advanceTimersByTimeAsync(JOB_STALL_BUDGET_MS / 2);

  expect(observer.getCurrentResult().isError).toBe(true);
  expect(readsAt).toHaveLength(30);
});
