import { describe, expect, it } from "vitest";

import { RUN_WAS_NOT_STARTED } from "../common/ui/copy";
import {
  selectionActionsFor,
  selectionOutcomeIn,
  selectionOutcomeLine,
  type SelectionOutcome,
} from "./missingSelectionLogic";

const PAGE = ["scene-a", "scene-b", "scene-c"] as const;

const actionNamed = (key: string, selected: ReadonlySet<string>) => {
  const found = selectionActionsFor(PAGE, selected).find((action) => action.key === key);
  if (found === undefined) throw new Error(`no action named ${key}`);
  return found;
};

describe("selectionActionsFor", () => {
  it("offers three gestures and no fourth", () => {
    expect(selectionActionsFor(PAGE, new Set()).map((action) => action.key)).toEqual([
      "selectAll",
      "invert",
      "selectNone",
    ]);
  });

  it("answers only scenes drawn from the loaded page", () => {
    for (const action of selectionActionsFor(PAGE, new Set(["scene-b"]))) {
      for (const id of action.resulting) {
        expect(PAGE, `${action.key} reached beyond the loaded page`).toContain(id);
      }
    }
  });

  it("selects everything on screen and nothing else", () => {
    expect(actionNamed("selectAll", new Set()).resulting).toEqual([...PAGE]);
  });

  it("clears the selection", () => {
    expect(actionNamed("selectNone", new Set(PAGE)).resulting).toEqual([]);
  });

  it("inverts over the loaded page", () => {
    expect(actionNamed("invert", new Set(["scene-b"])).resulting).toEqual(["scene-a", "scene-c"]);
    expect(actionNamed("invert", new Set(PAGE)).resulting).toEqual([]);
  });

  it("registers each gesture under the binding id Cove's own list page uses", () => {
    expect(
      selectionActionsFor(PAGE, new Set()).map((action) => [action.shortcutId, action.keys]),
    ).toEqual([
      ["list.select.all", "s a"],
      ["list.select.invert", "s i"],
      ["list.select.none", "s n"],
    ]);
  });
});

describe("selectionOutcomeLine", () => {
  it("states nothing until a press has been refused", () => {
    const quiet: SelectionOutcome[] = [
      { kind: "atRest" },
      { kind: "inFlight" },
      { kind: "started", jobId: "a-job" },
    ];
    for (const outcome of quiet) {
      expect(selectionOutcomeLine(outcome)).toBeNull();
    }
  });

  it("states that a refused run was not started", () => {
    expect(selectionOutcomeLine({ kind: "refused", refusal: "notStarted" })).toBe(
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

  it("reads every refusal, and a run with no job, as one that never started", () => {
    for (const answer of [
      { jobId: null, refusal: "noInstanceConnected" },
      { jobId: null, refusal: "providerUnreachable" },
      { jobId: null, refusal: "none" },
    ] as const) {
      expect(selectionOutcomeIn(answer)).toEqual({ kind: "refused", refusal: "notStarted" });
    }
  });
});
