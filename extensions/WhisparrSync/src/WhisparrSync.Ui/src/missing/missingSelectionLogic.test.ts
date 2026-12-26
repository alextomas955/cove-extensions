import { describe, expect, it } from "vitest";

import type { EndedRun } from "../common/lib/run";
import { PROVIDER_UNREACHABLE, RUN_WAS_NOT_STARTED } from "../common/ui/copy";
import {
  selectionOutcomeIn,
  selectionReport,
  type SelectionOutcome,
} from "./missingSelectionLogic";

describe("selectionReport", () => {
  const report = (outcome: SelectionOutcome, runReport: EndedRun | null) =>
    selectionReport(outcome, runReport, "StashDB", "this studio");

  it("states nothing until a press has been refused or a run has left a scene unchanged", () => {
    const quiet: SelectionOutcome[] = [
      { kind: "atRest" },
      { kind: "inFlight" },
      { kind: "started", jobId: "a-job" },
    ];
    for (const outcome of quiet) {
      expect(report(outcome, null)).toBeNull();
    }
  });

  it("states a refusal with the source and the entity named", () => {
    expect(
      report({ kind: "refused", sentence: "{provider} lists no scenes for {entity}." }, null),
    ).toEqual({ kind: "error", sentence: "StashDB lists no scenes for this studio." });
  });

  it("states what the last run reported, until a press is refused", () => {
    const skipped: EndedRun = {
      kind: "partly",
      failed: false,
      line: "0 scenes monitored, 2 excluded in Whisparr.",
    };
    expect(report({ kind: "atRest" }, skipped)).toEqual({ kind: "muted", sentence: skipped.line });
    expect(report({ kind: "refused", sentence: RUN_WAS_NOT_STARTED }, skipped)).toEqual({
      kind: "error",
      sentence: RUN_WAS_NOT_STARTED,
    });
  });
});

describe("selectionOutcomeIn", () => {
  it("reads a started run off a job id", () => {
    expect(selectionOutcomeIn({ jobId: "ext:missing-bulk:1", refusal: "none" })).toEqual({
      kind: "started",
      jobId: "ext:missing-bulk:1",
    });
  });

  it("states a refusal the way the grid states it", () => {
    expect(selectionOutcomeIn({ jobId: null, refusal: "providerUnreachable" })).toEqual({
      kind: "refused",
      sentence: PROVIDER_UNREACHABLE,
    });
  });

  it("reads a run with no job and no refusal as one that never started", () => {
    expect(selectionOutcomeIn({ jobId: null, refusal: "none" })).toEqual({
      kind: "refused",
      sentence: RUN_WAS_NOT_STARTED,
    });
  });
});
