import { beforeEach, expect, test, vi } from "vitest";

import type { BulkJobState } from "../../wire";
import { jobStatus } from "./testAnswers";
import { callsTo, onRoute, resetHost } from "./testHost";

vi.mock("@cove/runtime/api", () => import("./testHost"));

function answeringJob(jobId: string, answers: BulkJobState[]): void {
  onRoute("GET", `job-status/${jobId}`, () => {
    const answer = answers.shift();
    return answer === undefined
      ? Promise.reject(new Error("no job answer arranged"))
      : jobStatus(answer, { id: jobId });
  });
}

beforeEach(() => {
  resetHost();
});

const { announceCardsChanged, announceWhenRunEnds, onCardsChanged, onCardsRunning } =
  await import("./cardsChanged");

test("an announcement reaches every listener and carries what changed", () => {
  const heard: [string, readonly number[]][] = [];
  const stop = onCardsChanged((kind, coveIds) => heard.push([kind, coveIds]));

  announceCardsChanged("studio", [7, 8]);
  stop();
  announceCardsChanged("studio", [9]);

  expect(heard).toEqual([["studio", [7, 8]]]);
});

// A card read while the run is still going reports a state the next entity is about to leave.
test("nothing is announced until the run has stopped", async () => {
  vi.useFakeTimers();
  answeringJob("job-1", ["running", "completed"]);
  const heard: string[] = [];
  const stop = onCardsChanged((kind) => heard.push(kind));

  const waiting = announceWhenRunEnds("video", [4], "job-1");
  await vi.advanceTimersByTimeAsync(600);
  expect(heard).toEqual([]);

  await vi.advanceTimersByTimeAsync(1200);
  await waiting;

  expect(heard).toEqual(["video"]);
  expect(callsTo("GET", "job-status/job-1")).toHaveLength(2);
  stop();
  vi.useRealTimers();
});

// The run goes on in Cove whatever a poll from this browser came to.
test("a failed poll part way through a run does not end the wait for it", async () => {
  vi.useFakeTimers();
  onRoute("GET", "job-status/job-3", () => Promise.reject(new Error("the network dropped")));
  const heard: string[] = [];
  const stop = onCardsChanged((kind) => heard.push(kind));

  const waiting = announceWhenRunEnds("studio", [1], "job-3");
  await vi.advanceTimersByTimeAsync(600);
  expect(callsTo("GET", "job-status/job-3")).toHaveLength(1);
  onRoute("GET", "job-status/job-3", jobStatus("running", { id: "job-3" }));
  await vi.advanceTimersByTimeAsync(60 * 60_000);
  expect(heard).toEqual([]);

  onRoute("GET", "job-status/job-3", jobStatus("completed", { id: "job-3" }));
  await vi.advanceTimersByTimeAsync(4000);
  await waiting;

  expect(heard).toEqual(["studio"]);
  stop();
  vi.useRealTimers();
});

// The run is reported in the host's own job drawer, so a job Cove no longer answers for says
// nothing a reader needs; what is on screen is read again because the run may well have done its
// work.
test("polls that keep failing still announce", async () => {
  vi.useFakeTimers();
  answeringJob("job-2", []);
  const heard: string[] = [];
  const stop = onCardsChanged((kind) => heard.push(kind));

  const waiting = announceWhenRunEnds("studio", [1], "job-2");
  await vi.advanceTimersByTimeAsync(12_000);
  await waiting;

  expect(heard).toEqual(["studio"]);
  stop();
  vi.useRealTimers();
});

// The press settles in milliseconds and the run goes on. A surface told only at the end cannot tell
// a slow run from a press that never registered.
test("the run is announced as under way before it is waited on, and cleared after", async () => {
  vi.useFakeTimers();
  answeringJob("job-4", ["completed"]);
  const heard: string[] = [];
  const stop = onCardsRunning((kind, coveIds, running) =>
    heard.push(`${kind}:${coveIds.join(",")}:${String(running)}`),
  );

  const waiting = announceWhenRunEnds("studio", [7, 8], "job-4");
  expect(heard).toEqual(["studio:7,8:true"]);

  await vi.advanceTimersByTimeAsync(600);
  await waiting;

  expect(heard).toEqual(["studio:7,8:true", "studio:7,8:false"]);
  stop();
  vi.useRealTimers();
});

// Left set, a card would say it was being worked through for as long as the page stayed open.
test("a run whose wait failed still clears what it said was under way", async () => {
  vi.useFakeTimers();
  answeringJob("job-5", []);
  const heard: boolean[] = [];
  const stop = onCardsRunning((_kind, _coveIds, running) => heard.push(running));

  const waiting = announceWhenRunEnds("video", [4], "job-5");
  await vi.advanceTimersByTimeAsync(12_000);
  await waiting;

  expect(heard).toEqual([true, false]);
  stop();
  vi.useRealTimers();
});
