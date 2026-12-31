import { expect, test } from "vitest";

import {
  JOB_STALL_BUDGET_MS,
  jobEnding,
  nextReading,
  secondsLeft,
  type FollowedJob,
  type JobReading,
} from "./jobReading";

function job(over: Partial<FollowedJob> = {}): FollowedJob {
  return {
    status: "running",
    progress: 0.5,
    ...over,
  };
}

// Each read is [time in ms, progress].
function readThrough(
  reads: readonly (readonly [number, number])[],
  over: Partial<FollowedJob> = {},
): JobReading {
  let reading: JobReading | undefined;
  for (const [atMs, progress] of reads) {
    reading = nextReading(reading, job({ ...over, progress }), atMs);
  }
  if (reading === undefined) throw new Error("a reading needs at least one read");
  return reading;
}

const STALLED = readThrough([
  [0, 0.5],
  [JOB_STALL_BUDGET_MS, 0.5],
]);

test("the stall clock restarts when progress moves, in either direction", () => {
  const silent = [
    [0, 0.5],
    [JOB_STALL_BUDGET_MS - 1, 0.5],
  ] as const;

  expect(readThrough(silent).stalled).toBe(false);
  expect(STALLED.stalled).toBe(true);
  for (const revised of [0.6, 0.4]) {
    const moved = readThrough([...silent, [JOB_STALL_BUDGET_MS, revised]]);
    expect(moved.stalled).toBe(false);
    expect(nextReading(moved, moved.job, 2 * JOB_STALL_BUDGET_MS - 1).stalled).toBe(false);
    expect(nextReading(moved, moved.job, 2 * JOB_STALL_BUDGET_MS).stalled).toBe(true);
  }
});

test("a job that only counts up in its message is not stalled", () => {
  const planning = (atMs: number, subTask: string, before?: JobReading) =>
    nextReading(before, job({ progress: 0, subTask }), atMs);
  const first = planning(0, "Planning 1/9000000...");
  const second = planning(JOB_STALL_BUDGET_MS, "Planning 2000000/9000000...", first);

  expect(second.stalled).toBe(false);
  expect(planning(2 * JOB_STALL_BUDGET_MS, "Planning 2000000/9000000...", second).stalled).toBe(
    true,
  );
  expect(secondsLeft(second)).toBeNull();
});

test("the stall budget is longer than the silent end of a large scan", () =>
  expect(JOB_STALL_BUDGET_MS).toBeGreaterThan(60_000));

test("the furthest progress does not follow a figure that the host revised down", () => {
  const revised = readThrough([
    [0, 0.6],
    [1000, 0.4],
  ]);

  expect(revised.furthest).toBe(0.6);
  expect(revised.job.progress).toBe(0.4);
});

test("a steady rate gives the plain projection", () => {
  const steady = readThrough([
    [0, 0.4],
    [1000, 0.5],
    [2000, 0.6],
  ]);

  expect(secondsLeft(steady)).toBeCloseTo(4);
});

test("a slow first read decays instead of holding a bogus long estimate", () => {
  const reads: [number, number][] = [
    [0, 0.01],
    [7200, 0.02],
    [7400, 0.52],
  ];
  expect(secondsLeft(readThrough(reads))).toBeLessThan(60);

  reads.pop();
  for (let i = 1; i <= 8; i++) reads.push([7200 + i * 200, 0.02 + i * 0.1]);
  expect(secondsLeft(readThrough(reads))).toBeLessThan(10);
});

test.each([
  ["one read", [[0, 0.2]]],
  [
    "one rate, which is not smoothed yet",
    [
      [0, 0.2],
      [1000, 0.3],
    ],
  ],
  [
    "a silent read, which is not a rate",
    [
      [0, 0.2],
      [1000, 0.2],
      [2000, 0.3],
    ],
  ],
  [
    "a finished bar",
    [
      [0, 0.8],
      [1000, 0.9],
      [2000, 1],
    ],
  ],
] as const)("after %s the host's own estimate stands", (_case, reads) => {
  expect(secondsLeft(readThrough(reads, { etaSeconds: 77 }))).toBe(77);
  expect(secondsLeft(readThrough(reads))).toBeNull();
});

test.each([
  ["completed", { status: "completed" }, { kind: "completed" }],
  [
    "failed, with the job's reason",
    { status: "failed", error: "disk full" },
    { kind: "stopped", detail: "disk full" },
  ],
  [
    "cancelled, with the job's reason",
    { status: "cancelled", error: "Cove shut down" },
    { kind: "stopped", detail: "Cove shut down" },
  ],
  [
    "failed with no reason",
    { status: "failed" },
    { kind: "stopped", detail: "the job did not complete" },
  ],
] as const)("a job that is %s has ended, however long it was silent", (_case, over, ending) => {
  const reading = nextReading(STALLED, job(over), 3 * JOB_STALL_BUDGET_MS);

  expect(reading.stalled).toBe(true);
  expect(jobEnding({ data: reading, isError: false })).toEqual(ending);
});

// The page does not know the last two, which must never read as a finished rename.
test.each(["pending", "running", "queued", "Completed"])(
  "a job that is %s runs until it stalls, and then nobody knows how it ended",
  (status) => {
    const over = { status: status as FollowedJob["status"] };
    const running = nextReading(undefined, job(over), 0);

    expect(jobEnding({ data: running, isError: false })).toBeNull();
    expect(
      jobEnding({ data: nextReading(running, running.job, JOB_STALL_BUDGET_MS), isError: false }),
    ).toEqual({
      kind: "unconfirmed",
      detail:
        "the job stopped reporting progress. It may still be running, so check your library before trying again",
    });
  },
);

test("a job Cove no longer answers for is unconfirmed, whatever was read before", () => {
  const unanswered = {
    kind: "unconfirmed",
    detail:
      "Cove stopped answering when asked about this job. It may still be running, so check your library before trying again",
  };

  expect(jobEnding({ data: undefined, isError: true })).toEqual(unanswered);
  expect(jobEnding({ data: nextReading(undefined, job(), 0), isError: true })).toEqual(unanswered);
  expect(jobEnding({ data: undefined, isError: false })).toBeNull();
});
