import { describe, expect, it } from "vitest";

import { PROVIDER_UNREACHABLE, RUN_WAS_NOT_STARTED } from "../common/ui/copy";
import {
  selectionOutcomeIn,
  selectionOutcomeLine,
  type SelectionOutcome,
} from "./missingSelectionLogic";

describe("selectionOutcomeLine", () => {
  const line = (outcome: SelectionOutcome, runProblem: string | null) =>
    selectionOutcomeLine(outcome, runProblem, "StashDB", "this studio");

  it("states nothing until a press has been refused or a run has left a scene unchanged", () => {
    const quiet: SelectionOutcome[] = [
      { kind: "atRest" },
      { kind: "inFlight" },
      { kind: "started", jobId: "a-job" },
    ];
    for (const outcome of quiet) {
      expect(line(outcome, null)).toBeNull();
    }
  });

  it("states a refusal with the source and the entity named", () => {
    expect(
      line({ kind: "refused", sentence: "{provider} lists no scenes for {entity}." }, null),
    ).toBe("StashDB lists no scenes for this studio.");
  });

  it("states the problem the last run reported, until a press is refused", () => {
    const problem = "1 scene monitored, 2 failed.";
    expect(line({ kind: "atRest" }, problem)).toBe(problem);
    expect(line({ kind: "refused", sentence: RUN_WAS_NOT_STARTED }, problem)).toBe(
      RUN_WAS_NOT_STARTED,
    );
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
