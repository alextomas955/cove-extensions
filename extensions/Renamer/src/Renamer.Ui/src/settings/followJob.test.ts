// @vitest-environment jsdom
// When the job is read: how many reads are in flight, how long the gaps are, and when they stop.
// Registers the interceptor that turns a failed request into an ApiError carrying its status.
import "../common/lib/wireErrors";
import { QueryObserver } from "@tanstack/react-query";
import { afterEach, beforeEach, expect, test, vi } from "vitest";

import { createTestQueryClient } from "@cove-extensions/ui-shared/testQueryClient";
import { jsonResponse } from "../common/lib/testResponses";
import type { RenamerJobStatus } from "../wire";
import { followJobOptions } from "./followJob";
import { JOB_STALL_BUDGET_MS } from "./jobFollowLogic";

const host = vi.hoisted(() => ({
  // When each read started, on the fake clock.
  readsAt: [] as number[],
  answer: (): Promise<Response> => Promise.reject(new Error("unscripted read")),
}));

vi.mock("@cove/runtime/api", () => ({
  extensionFetch: () => {
    host.readsAt.push(Date.now());
    return host.answer();
  },
}));

function answers(over: Partial<RenamerJobStatus> = {}) {
  return jsonResponse({
    id: "j1",
    status: "running",
    progress: 0.5,
    subTask: null,
    error: null,
    etaSeconds: null,
    ...over,
  } satisfies RenamerJobStatus);
}

let stop: () => void = () => undefined;

function follow(jobId: string | null) {
  const observer = new QueryObserver(createTestQueryClient(), followJobOptions(jobId));
  stop = observer.subscribe(() => undefined);
  return observer;
}

beforeEach(() => {
  vi.useFakeTimers({ now: 0 });
  host.readsAt.length = 0;
});

afterEach(() => {
  stop();
  vi.useRealTimers();
});

test("a read slower than the interval has no second read beside it", async () => {
  host.answer = () =>
    new Promise((resolve) => {
      setTimeout(() => {
        resolve(answers());
      }, 5000);
    });
  follow("j1");

  await vi.advanceTimersByTimeAsync(5900);
  expect(host.readsAt).toHaveLength(1);
  await vi.advanceTimersByTimeAsync(200);
  expect(host.readsAt).toHaveLength(2);
});

test("a completed job is not read again", async () => {
  host.answer = () => answers({ status: "completed", progress: 1 });
  follow("j1");

  await vi.advanceTimersByTimeAsync(60_000);

  expect(host.readsAt).toHaveLength(1);
});

test("the reads stop with the page", async () => {
  host.answer = () => answers();
  follow("j1");
  await vi.advanceTimersByTimeAsync(2500);
  const reads = host.readsAt.length;
  expect(reads).toBe(3);

  stop();
  await vi.advanceTimersByTimeAsync(30_000);

  expect(host.readsAt).toHaveLength(reads);
});

test("no job is no request", async () => {
  follow(null);

  await vi.advanceTimersByTimeAsync(5000);

  expect(host.readsAt).toEqual([]);
});

test("failed reads are repeated with growing gaps, and an answer ends the outage", async () => {
  host.answer = () => jsonResponse("unavailable", 503);
  const observer = follow("j1");

  await vi.advanceTimersByTimeAsync(10_500);
  // Two seconds after the first failure, then four at most, so a host that is back is noticed soon.
  expect(host.readsAt).toEqual([0, 2000, 6000, 10_000]);

  host.answer = () => answers();
  await vi.advanceTimersByTimeAsync(4000);
  expect(observer.getCurrentResult().data?.job.status).toBe("running");
  expect(observer.getCurrentResult().failureCount).toBe(0);
});

test("a host that never answers again ends the follow well inside the stall budget", async () => {
  host.answer = () => jsonResponse("unavailable", 503);
  const observer = follow("j1");

  await vi.advanceTimersByTimeAsync(JOB_STALL_BUDGET_MS / 2);

  expect(observer.getCurrentResult().isError).toBe(true);
  expect(host.readsAt).toHaveLength(30);
});
