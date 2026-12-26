import { beforeEach, describe, expect, it, vi } from "vitest";

import type { BulkJobStatus } from "../../wire";
import { jobStatus } from "./testAnswers";
import { errorAnswer, onRoute, resetHost, type RouteAnswer } from "./testHost";
import { endedRunReport, followedRun, reportOfRun, type RunReport } from "./runReport";

vi.mock("@cove/runtime/api", () => import("./testHost"));

const NOT_READ: RunReport = {
  tone: "problem",
  line: "Cove could not read the job's result. Check Settings → Operations → Jobs.",
};

describe("what an ended run says", () => {
  const run = (over: Partial<BulkJobStatus>): BulkJobStatus => ({
    id: "job-1",
    status: "completed",
    progress: 1,
    subTask: null,
    error: null,
    summary: null,
    entitiesTotal: null,
    entitiesApplied: null,
    entitiesRefused: null,
    entitiesPassedOver: null,
    ...over,
  });

  it.each<[string, Partial<BulkJobStatus>, RunReport["tone"], string]>([
    ["a run with no failure", { summary: "2 files linked." }, "info", "2 files linked."],
    [
      "a completed run that failed in part",
      { summary: "No files were linked.", entitiesRefused: 1 },
      "problem",
      "No files were linked.",
    ],
    [
      "a failed run with a summary",
      {
        status: "failed",
        summary: "Nothing was added. 1 scene failed.",
        error: "Whisparr stopped.",
      },
      "failed",
      "Nothing was added. 1 scene failed.",
    ],
    [
      "a failed run with an error alone",
      { status: "failed", error: "Whisparr stopped answering." },
      "failed",
      "Whisparr stopped answering.",
    ],
    [
      "a cancelled run with a summary",
      { status: "cancelled", summary: "1 scene added, then cancelled." },
      "problem",
      "1 scene added, then cancelled.",
    ],
    [
      "a run cancelled before it started",
      { status: "cancelled" },
      "problem",
      "The job was cancelled.",
    ],
  ])("states %s", (_named, over, tone, line) => {
    expect(endedRunReport(run(over))).toEqual({ tone, line });
  });

  it("states nothing for a run that has not ended", () => {
    expect(endedRunReport(undefined)).toBeNull();
    expect(endedRunReport(run({ status: "pending" }))).toBeNull();
    expect(endedRunReport(run({ status: "running" }))).toBeNull();
  });
});

describe("a run a page follows", () => {
  it("is one whose result could not be read once Cove answers for it no more", () => {
    expect(followedRun("job-1", { data: jobStatus("running"), isError: true })).toEqual({
      state: "ended",
      ...NOT_READ,
    });
  });
});

describe("what a run over the cards on screen has to say", () => {
  beforeEach(resetHost);

  const CHANGED_ALL = jobStatus("completed", { summary: "2 scenes added.", entitiesApplied: 2 });
  const NOTHING_TO_SEND = "Nothing was monitored. Cove found no scene to send to Whisparr.";
  const SEARCHING = "Whisparr is searching for 2 scenes.";

  it.each<[string, RouteAnswer<"GET", "job-status/job-1">, boolean, RunReport | null]>([
    ["nothing where every item changed", CHANGED_ALL, false, null],
    [
      "its line where an item was skipped",
      jobStatus("completed", { summary: "1 scene added, 1 skipped.", entitiesPassedOver: 1 }),
      false,
      { tone: "info", line: "1 scene added, 1 skipped." },
    ],
    [
      "its line where it found no item, because no card changes",
      jobStatus("completed", { summary: NOTHING_TO_SEND }),
      false,
      { tone: "info", line: NOTHING_TO_SEND },
    ],
    [
      "its line where every item was searched for, because no card shows that",
      jobStatus("completed", { summary: SEARCHING, entitiesRefused: 0 }),
      true,
      { tone: "info", line: SEARCHING },
    ],
    [
      "that it runs where Cove lost it for a time",
      jobStatus("running"),
      false,
      {
        tone: "info",
        line: "The job is running. Its result will be in Settings → Operations → Jobs.",
      },
    ],
    [
      "that it waits where Cove lost it for a time",
      jobStatus("pending"),
      false,
      {
        tone: "info",
        line: "The job waits for other jobs. Its result will be in Settings → Operations → Jobs.",
      },
    ],
    ["that its result could not be read", errorAnswer(404), false, NOT_READ],
  ])("is %s", async (_named, status, isSearch, expected) => {
    onRoute("GET", "job-status/job-1", status);

    expect(await reportOfRun("job-1", isSearch)).toEqual(expected);
  });
});
