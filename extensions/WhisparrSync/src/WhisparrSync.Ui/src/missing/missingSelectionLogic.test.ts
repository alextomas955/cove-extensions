import { describe, expect, it } from "vitest";

import { PROVIDER_UNREACHABLE, RUN_WAS_NOT_STARTED } from "../common/ui/copy";
import {
  runRefusalsOf,
  type RunRefusals,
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
  const line = (outcome: SelectionOutcome, refusals: RunRefusals | null) =>
    selectionOutcomeLine(outcome, refusals, "StashDB", "this studio");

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

  it.each([
    [
      { refused: 2, total: 3, summary: null },
      "2 of 3 scenes failed. The reason is in Settings → Operations → Jobs.",
    ],
    [
      { refused: 1, total: 1200, summary: null },
      "1 of 1,200 scenes failed. The reason is in Settings → Operations → Jobs.",
    ],
    [
      { refused: 2, total: 3, summary: "1 scene monitored, 2 failed." },
      "1 scene monitored, 2 failed.",
    ],
  ])("states what a finished run left unchanged: %o", (refusals, expected) => {
    expect(line({ kind: "atRest" }, refusals)).toBe(expected);
  });
});

describe("runRefusalsOf", () => {
  const ended = {
    id: "job-1",
    status: "completed",
    progress: 100,
    subTask: null,
    error: null,
  } as const;

  it.each([
    [1, 2, { refused: 2, total: 3, summary: "1 scene monitored, 2 failed." }],
    [3, 0, null],
  ])("reads %i applied and %i refused out of 3 as %o", (applied, refused, expected) => {
    expect(
      runRefusalsOf({
        ...ended,
        summary: "1 scene monitored, 2 failed.",
        entitiesTotal: 3,
        entitiesApplied: applied,
        entitiesRefused: refused,
        entitiesPassedOver: 0,
      }),
    ).toEqual(expected);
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
