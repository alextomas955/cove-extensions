import { afterEach, beforeEach, expect, test, vi } from "vitest";

import type { BulkJobState } from "../../wire";
import { jobStatus } from "./testAnswers";
import { callsTo, errorAnswer, onRoute, resetHost } from "./testHost";

vi.mock("@cove/runtime/api", () => import("./testHost"));

function answeringJob(jobId: string, answers: BulkJobState[]): void {
  onRoute("GET", `job-status/${jobId}`, () => {
    const answer = answers.shift();
    return answer === undefined
      ? Promise.reject(new Error("no job answer arranged"))
      : jobStatus(answer);
  });
}

beforeEach(() => {
  resetHost();
  vi.useFakeTimers();
});

afterEach(() => {
  vi.useRealTimers();
});

const { announceCardsChanged, announceWhenRunEnds, onCardsChanged, onCardsRunning } =
  await import("./cardsChanged");

// Everything the two kinds of announcement say, in the order they say it.
function listen(): { heard: string[]; stop: () => void } {
  const heard: string[] = [];
  const stops = [
    onCardsChanged((kind, coveIds) => heard.push(`${kind} ${coveIds.toString()} changed`)),
    onCardsRunning((kind, coveIds, running) =>
      heard.push(`${kind} ${coveIds.join(",")} ${running ? "running" : "stopped"}`),
    ),
  ];
  return {
    heard,
    stop: () => {
      for (const stop of stops) stop();
    },
  };
}

test("an announcement reaches every listener and carries what changed", () => {
  const { heard, stop } = listen();

  announceCardsChanged("studio", [7, 8]);
  stop();
  announceCardsChanged("studio", [9]);

  expect(heard).toEqual(["studio 7,8 changed"]);
});

// The press settles in milliseconds and the run goes on. A surface told only at the end cannot tell
// a slow run from a press that never registered, and a card read before the end reports a state the
// next entity is about to leave.
test("a run is announced as under way at once, and as changed only when it has stopped", async () => {
  answeringJob("job-1", ["running", "completed"]);
  const { heard, stop } = listen();

  const waiting = announceWhenRunEnds("video", [4, 5], "job-1");
  expect(heard).toEqual(["video 4,5 running"]);
  await vi.advanceTimersByTimeAsync(600);
  expect(heard).toEqual(["video 4,5 running"]);

  await vi.advanceTimersByTimeAsync(1200);

  await expect(waiting).resolves.toEqual(jobStatus("completed"));
  expect(heard).toEqual(["video 4,5 running", "video 4,5 stopped", "video 4,5 changed"]);
  expect(callsTo("GET", "job-status/job-1")).toHaveLength(2);
  stop();
});

// The run goes on in Cove whatever a poll from this browser came to.
test("a failed poll part way through a run does not end the wait for it", async () => {
  onRoute("GET", "job-status/job-3", () => Promise.reject(new Error("the network dropped")));
  const { heard, stop } = listen();

  const waiting = announceWhenRunEnds("studio", [1], "job-3");
  await vi.advanceTimersByTimeAsync(600);
  expect(callsTo("GET", "job-status/job-3")).toHaveLength(1);
  onRoute("GET", "job-status/job-3", jobStatus("running"));
  await vi.advanceTimersByTimeAsync(60 * 60_000);
  expect(heard).toEqual(["studio 1 running"]);

  onRoute("GET", "job-status/job-3", jobStatus("completed"));
  await vi.advanceTimersByTimeAsync(4000);
  await waiting;

  expect(heard).toEqual(["studio 1 running", "studio 1 stopped", "studio 1 changed"]);
  stop();
});

// What is on screen is read again because the run may well have done its work. Left as under way, a
// card would say so for as long as the page stayed open.
test("polls that keep failing still announce the end, with no status", async () => {
  answeringJob("job-2", []);
  const { heard, stop } = listen();

  const waiting = announceWhenRunEnds("studio", [1], "job-2");
  await vi.advanceTimersByTimeAsync(12_000);

  await expect(waiting).resolves.toBeNull();
  expect(heard).toEqual(["studio 1 running", "studio 1 stopped", "studio 1 changed"]);
  stop();
});

test("a run Cove holds no longer is announced as over after one poll", async () => {
  onRoute("GET", "job-status/job-4", errorAnswer(404));
  const { heard, stop } = listen();

  const waiting = announceWhenRunEnds("studio", [1], "job-4");
  await vi.advanceTimersByTimeAsync(12_000);

  await expect(waiting).resolves.toBeNull();
  expect(callsTo("GET", "job-status/job-4")).toHaveLength(1);
  expect(heard).toEqual(["studio 1 running", "studio 1 stopped", "studio 1 changed"]);
  stop();
});
