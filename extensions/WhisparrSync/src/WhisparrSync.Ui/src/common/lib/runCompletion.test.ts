// @vitest-environment jsdom
import { QueryObserver } from "@tanstack/react-query";
import { afterEach, beforeEach, expect, onTestFinished, test, vi } from "vitest";

import type { BulkJobState } from "../../wire";
import { jobStatus } from "./testAnswers";
import { callsTo, errorAnswer, onRoute, resetHost } from "./testHost";
import { createTestQueryClient } from "./testQueryClient";
import { followRunOptions, pollDelayMs, runHasStopped } from "./runCompletion";

vi.mock("@cove/runtime/api", () => import("./testHost"));

beforeEach(() => {
  resetHost();
  vi.useFakeTimers();
});

afterEach(() => {
  vi.useRealTimers();
});

const STATUS = "job-status/job-1";

// Follows the job for longer than any wait between two reads, and answers what the follow holds.
async function followed() {
  const observer = new QueryObserver(createTestQueryClient(), followRunOptions("job-1"));
  onTestFinished(observer.subscribe(() => undefined));
  await vi.advanceTimersByTimeAsync(60_000);
  return observer.getCurrentResult();
}

// Transcribed by hand from the wire enum. A list computed from the module it checks would agree
// with itself whatever it says.
const STATES: BulkJobState[] = ["pending", "running", "completed", "failed", "cancelled"];

// A run that failed or was cancelled may have acted on part of the selection before it stopped, so
// what it changed is read again for those too.
test("a run is stopped in every state that is not pending or running", () => {
  expect(STATES.filter(runHasStopped)).toEqual(["completed", "failed", "cancelled"]);
});

test("the wait grows with each ask and settles at a ceiling", () => {
  expect([1, 2, 3, 4].map(pollDelayMs)).toEqual([500, 1000, 2000, 4000]);
  expect(pollDelayMs(20)).toBe(4000);
});

test("a status read that got no answer is sent again, and the run is followed until it stops", async () => {
  onRoute("GET", STATUS, () => {
    const asked = callsTo("GET", STATUS).length;
    if (asked === 1) return Promise.reject(new Error("the connection dropped"));
    return jobStatus(asked === 2 ? "running" : "completed");
  });

  expect((await followed()).data).toEqual(jobStatus("completed"));
  expect(callsTo("GET", STATUS)).toHaveLength(3);
});

test("a job that is gone ends the follow after one read", async () => {
  onRoute("GET", STATUS, errorAnswer(404));

  expect((await followed()).isError).toBe(true);
  expect(callsTo("GET", STATUS)).toHaveLength(1);
});

test("a status that never answers ends the follow after five more reads", async () => {
  onRoute("GET", STATUS, () => Promise.reject(new Error("the connection dropped")));

  expect((await followed()).isError).toBe(true);
  expect(callsTo("GET", STATUS)).toHaveLength(6);
});
