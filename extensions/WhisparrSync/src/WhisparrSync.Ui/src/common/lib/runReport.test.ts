import { describe, expect, it } from "vitest";

import type { BulkJobStatus } from "../../wire";
import { RUN_DID_NOT_FINISH } from "../ui/copy";
import { endedRunReport } from "./runReport";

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

  it.each<[string, Partial<BulkJobStatus>, "problem" | "info", string]>([
    ["a run with no failure", { summary: "2 files linked." }, "info", "2 files linked."],
    [
      "a completed run that failed in part",
      { summary: "No files were linked.", entitiesRefused: 1 },
      "problem",
      "No files were linked.",
    ],
    [
      "a failed run with a summary",
      { status: "failed", summary: "0 scenes added, 1 failed.", error: "Whisparr stopped." },
      "problem",
      "0 scenes added, 1 failed.",
    ],
    [
      "a failed run with an error alone",
      { status: "failed", error: "Whisparr stopped answering." },
      "problem",
      "Whisparr stopped answering.",
    ],
    [
      "a cancelled run with a summary",
      { status: "cancelled", summary: "1 scene added, then stopped." },
      "problem",
      "1 scene added, then stopped.",
    ],
    ["a run cancelled before it started", { status: "cancelled" }, "problem", RUN_DID_NOT_FINISH],
  ])("states %s", (_named, over, tone, line) => {
    expect(endedRunReport(run(over))).toEqual({ tone, line });
  });

  it("states nothing for a run that has not ended", () => {
    expect(endedRunReport(undefined)).toBeNull();
    expect(endedRunReport(run({ status: "pending" }))).toBeNull();
    expect(endedRunReport(run({ status: "running" }))).toBeNull();
  });
});
