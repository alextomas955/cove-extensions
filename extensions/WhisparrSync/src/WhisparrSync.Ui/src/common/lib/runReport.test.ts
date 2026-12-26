import { describe, expect, it } from "vitest";

import type { BulkJobStatus } from "../../wire";
import { jobStatus } from "./testAnswers";
import { endedRunReport, followedRun, reportOfRun, type RunReport } from "./runReport";

const NOT_READ: RunReport = {
  tone: "problem",
  line: "Cove could not read the job's result. Check Settings → Operations → Jobs.",
};

describe("what an ended run says", () => {
  it.each<[string, BulkJobStatus, RunReport["tone"], string]>([
    [
      "a run with no failure",
      jobStatus("completed", { summary: "2 files linked." }),
      "info",
      "2 files linked.",
    ],
    [
      "a completed run that failed in part",
      jobStatus("completed", { summary: "No files were linked.", entitiesRefused: 1 }),
      "problem",
      "No files were linked.",
    ],
    [
      "a failed run with a summary",
      jobStatus("failed", {
        summary: "Nothing was added. 1 scene failed.",
        error: "Whisparr stopped.",
      }),
      "failed",
      "Nothing was added. 1 scene failed.",
    ],
    [
      "a failed run with an error alone",
      jobStatus("failed", { error: "Whisparr stopped answering." }),
      "failed",
      "Whisparr stopped answering.",
    ],
    [
      "a cancelled run with a summary",
      jobStatus("cancelled", { summary: "1 scene added, then cancelled." }),
      "problem",
      "1 scene added, then cancelled.",
    ],
    [
      "a run cancelled before it started",
      jobStatus("cancelled"),
      "problem",
      "The job was cancelled.",
    ],
  ])("states %s", (_named, run, tone, line) => {
    expect(endedRunReport(run)).toEqual({ tone, line });
  });

  it("states nothing for a run that has not ended", () => {
    expect(endedRunReport(undefined)).toBeNull();
    expect(endedRunReport(jobStatus("pending"))).toBeNull();
    expect(endedRunReport(jobStatus("running"))).toBeNull();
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
  const CHANGED_ALL = jobStatus("completed", { summary: "2 scenes added.", entitiesApplied: 2 });
  const NOTHING_TO_SEND = "Nothing was monitored. Cove found no scene to send to Whisparr.";
  const SEARCHING = "Whisparr is searching for 2 scenes.";

  it.each<[string, BulkJobStatus | null, boolean, RunReport | null]>([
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
      jobStatus("completed", { summary: SEARCHING, entitiesApplied: 2 }),
      true,
      { tone: "info", line: SEARCHING },
    ],
    ["that its result could not be read", null, false, NOT_READ],
  ])("is %s", (_named, last, isSearch, expected) => {
    expect(reportOfRun(last, isSearch)).toEqual(expected);
  });
});
