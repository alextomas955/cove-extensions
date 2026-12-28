// @vitest-environment jsdom
import { QueryObserver } from "@tanstack/react-query";
import { beforeEach, expect, onTestFinished, test, vi } from "vitest";

import { jobStatus } from "./testAnswers";
import { callsTo, errorAnswer, onRoute } from "./testHost";
import { createTestQueryClient } from "@cove-extensions/ui-shared/testQueryClient";
import { followRunOptions, pollDelayMs } from "./runCompletion";

beforeEach(() => {
  vi.useFakeTimers();
});

const STATUS = "job-status/job-1";

// Longer than any wait between two reads.
async function followed() {
  const observer = new QueryObserver(createTestQueryClient(), followRunOptions("job-1"));
  onTestFinished(observer.subscribe(() => undefined));
  await vi.advanceTimersByTimeAsync(60_000);
  return observer.getCurrentResult();
}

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

test("Cove refreshing its data does not read a finished run again", async () => {
  onRoute("GET", STATUS, () =>
    callsTo("GET", STATUS).length === 1 ? jobStatus("completed") : errorAnswer(404),
  );
  const queryClient = createTestQueryClient();
  const observer = new QueryObserver(queryClient, followRunOptions("job-1"));
  onTestFinished(observer.subscribe(() => undefined));
  await vi.advanceTimersByTimeAsync(60_000);

  await queryClient.invalidateQueries();

  expect(callsTo("GET", STATUS)).toHaveLength(1);
  expect(observer.getCurrentResult().data).toEqual(jobStatus("completed"));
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
