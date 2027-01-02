import { describe, expect, it } from "vitest";

import { jobStatus } from "./testAnswers";
import {
  followedRun,
  problemIn,
  runOf,
  unshownResult,
  type EndedRun,
  type FollowedJob,
  type Run,
} from "./run";

const NOT_READ: Run = {
  kind: "unknown",
  line: "Cove could not read the job's result. Check Settings → Operations → Jobs.",
};

describe("the run a job status names", () =>
  it.each<[string, FollowedJob | null, Run]>([
    ["a job that waits", jobStatus("pending"), { kind: "underWay", queued: true }],
    ["a job under way", jobStatus("running"), { kind: "underWay", queued: false }],
    ...[
      ["Adding scenes, 40 of 1,128.", "40 of 1,128"],
      ["Linking files, 0 of 1 scene.", "0 of 1"],
      ["Linking files, 40 of 128 scenes.", "40 of 128"],
      [
        "Waiting for Whisparr to finish reading these performers' scene lists. This can take several minutes.",
      ],
    ].map(([line, figures]): [string, FollowedJob, Run] => [
      `a sync that states ${line}`,
      jobStatus("running", { subTask: line }),
      { kind: "underWay", queued: false, part: { line, figures } },
    ]),
    [
      "a sync that states a step of its part",
      jobStatus("running", {
        subTask: "Linking files, 64 of 128 scenes. Waiting for Whisparr to read its folders again.",
      }),
      {
        kind: "underWay",
        queued: false,
        part: { line: "Linking files, 64 of 128 scenes.", figures: "64 of 128" },
      },
    ],
    [
      "a job that states another step",
      jobStatus("running", { subTask: "Linking your files." }),
      { kind: "underWay", queued: false },
    ],
    [
      "a job that changed every item",
      jobStatus("completed", { summary: "2 scenes added.", unitsSucceeded: 2 }),
      { kind: "done", line: "2 scenes added." },
    ],
    [
      "a job that had no item",
      jobStatus("completed", { summary: "Cove found no scene to send to Whisparr." }),
      { kind: "nothingToDo", line: "Cove found no scene to send to Whisparr." },
    ],
    [
      "a job that skipped an item",
      jobStatus("completed", {
        summary: "1 scene added, 1 skipped.",
        unitsSucceeded: 1,
        unitsSkipped: 1,
      }),
      { kind: "partly", failed: false, line: "1 scene added, 1 skipped." },
    ],
    [
      "a job in which an item failed",
      jobStatus("completed", { summary: "No files were linked.", unitsFailed: 1 }),
      { kind: "partly", failed: true, line: "No files were linked." },
    ],
    [
      "a failed job with a summary",
      jobStatus("failed", {
        summary: "Nothing was added. Whisparr refused all 2 scenes.",
        error: "Whisparr stopped.",
      }),
      {
        kind: "stopped",
        cancelled: false,
        line: "Nothing was added. Whisparr refused all 2 scenes.",
      },
    ],
    [
      "a failed job with an error alone",
      jobStatus("failed", { error: "Whisparr stopped answering." }),
      { kind: "stopped", cancelled: false, line: "Whisparr stopped answering." },
    ],
    [
      "a cancelled job with a summary",
      jobStatus("cancelled", { summary: "1 scene added, then cancelled." }),
      { kind: "stopped", cancelled: true, line: "1 scene added, then cancelled." },
    ],
    [
      "a job cancelled before it started",
      jobStatus("cancelled"),
      { kind: "stopped", cancelled: true, line: "The job was cancelled." },
    ],
    ["a job Cove no longer answers for", null, NOT_READ],
  ])("is read from %s", (_named, status, expected) => expect(runOf(status)).toEqual(expected)));

describe("a run a page follows", () => {
  it("is one whose result could not be read once Cove answers for it no more", () =>
    expect(followedRun("job-1", { data: jobStatus("running"), isError: true })).toEqual(NOT_READ));

  it("is under way until its first status is read", () =>
    expect(followedRun("job-1", { data: undefined, isError: false })).toEqual({
      kind: "underWay",
      queued: false,
    }));
});

it.each<[string, EndedRun, ReturnType<typeof problemIn>]>([
  ["no problem in a run that did it all", { kind: "done", line: "" }, null],
  ["no problem in a run with nothing to do", { kind: "nothingToDo", line: "" }, null],
  ["no problem in a skipped item", { kind: "partly", failed: false, line: "" }, null],
  ["a problem in a failed item", { kind: "partly", failed: true, line: "" }, "problem"],
  ["a problem in a cancelled run", { kind: "stopped", cancelled: true, line: "" }, "problem"],
  ["a problem in a failed run", { kind: "stopped", cancelled: false, line: "" }, "problem"],
  ["a problem in an unknown end", { kind: "unknown", line: "" }, "problem"],
])("there is %s", (_named, run, expected) => expect(problemIn(run)).toBe(expected));

describe("what a run over the cards on screen has to say", () => {
  const DONE: Run = { kind: "done", line: "Whisparr is searching for 2 scenes." };
  const NOTHING_TO_SEND: Run = { kind: "nothingToDo", line: "Nothing was monitored." };
  const SKIPPED: Run = { kind: "partly", failed: false, line: "1 scene added, 1 skipped." };

  it.each<[string, Run | null, boolean, EndedRun | null]>([
    ["nothing where every item changed", DONE, false, null],
    ["its line where an item was skipped", SKIPPED, false, SKIPPED],
    ["its line where it found no item", NOTHING_TO_SEND, false, NOTHING_TO_SEND],
    ["its line where it searched, because no card shows that", DONE, true, DONE],
    ["nothing while it is under way", { kind: "underWay", queued: false }, true, null],
  ])("is %s", (_named, run, isSearch, expected) =>
    expect(unshownResult(run, isSearch)).toEqual(expected),
  );
});
