import { expect, test } from "vitest";

import type { Run } from "../common/lib/run";
import {
  CHANGE_NEEDS_CONFIGURE_PERMISSION,
  RUN_START_NOT_CONFIRMED,
  RUN_WAS_NOT_STARTED,
  SETUP_INCOMPLETE_REFUSED,
} from "../common/ui/copy";
import {
  runCovers,
  runningOf,
  runOutcome,
  startedNothing,
  type MissingRun,
  type RunNarrowing,
  type RunPress,
} from "./missingRunLogic";

const WHOLE_LIST = { q: "", filters: {} };

const TICKED: MissingRun = {
  kind: "scenes",
  verb: "monitor",
  providerSceneIds: ["scene-a", "scene-b"],
};

const overEverything = (narrowing: RunNarrowing): MissingRun => ({
  kind: "everything",
  verb: "monitor",
  narrowing,
});

test("a run over a selection covers the scenes it named and no other", () => {
  expect(runCovers(TICKED, "scene-a", WHOLE_LIST)).toBe(true);
  expect(runCovers(TICKED, "scene-b", WHOLE_LIST)).toBe(true);
  expect(runCovers(TICKED, "scene-c", WHOLE_LIST)).toBe(false);
});

test.each([
  ["the list it was started over", { q: "", filters: { year: "2024" } }, true],
  ["a narrower list", { q: "harbor", filters: { performer: "p-1", year: "2024" } }, true],
  ["the list with its filter cleared", WHOLE_LIST, false],
  ["the list with another value of its filter", { q: "", filters: { year: "2023" } }, false],
])("a run over a filtered list covers %s: %s", (_named, shown, covered) => {
  const run = overEverything({ q: "", filters: { year: "2024" } });

  expect(runCovers(run, "scene-a", shown)).toBe(covered);
});

test("a run over a searched list covers no card once the search is cleared", () => {
  const run = overEverything({ q: "harbor", filters: {} });

  expect(runCovers(run, "scene-a", { q: "harbor", filters: {} })).toBe(true);
  expect(runCovers(run, "scene-a", WHOLE_LIST)).toBe(false);
});

test("no run covers nothing", () => {
  expect(runCovers(null, "scene-a", WHOLE_LIST)).toBe(false);
});

const answered = (
  jobId: string | null,
  refusal: "none" | "providerUnreachable" = "none",
  sent: MissingRun = TICKED,
): RunPress => ({ kind: "answered", sent, answer: { jobId, refusal } });

const UNDER_WAY: Run = { kind: "underWay", queued: false };
const DONE: Run = { kind: "done", line: "2 scenes monitored." };
const PARTLY: Run = { kind: "partly", failed: true, line: "1 scene monitored, 1 refused." };
const SKIPPED: Run = { kind: "partly", failed: false, line: "1 scene monitored, 1 excluded." };

// What the tab waits on, whether the press started nothing, and what is said of it.
test.each<
  [string, RunPress, Run | null, MissingRun | null, boolean, ReturnType<typeof runOutcome>]
>([
  ["no press", { kind: "atRest" }, null, null, false, null],
  ["a press on its way", { kind: "inFlight", sent: TICKED }, null, TICKED, false, null],
  [
    "a press with no answer",
    { kind: "unanswered", sent: TICKED },
    null,
    null,
    true,
    { kind: "warning", sentence: RUN_START_NOT_CONFIRMED },
  ],
  [
    "a press Cove did not take",
    { kind: "unanswered", sent: TICKED, notTaken: true },
    null,
    null,
    true,
    { kind: "error", sentence: RUN_WAS_NOT_STARTED },
  ],
  [
    "a press Cove's setup stopped",
    { kind: "refused", sent: TICKED, by: "setup" },
    null,
    null,
    true,
    { kind: "error", sentence: SETUP_INCOMPLETE_REFUSED },
  ],
  [
    "a press the account may not make",
    { kind: "refused", sent: TICKED, by: "permission" },
    null,
    null,
    true,
    { kind: "error", sentence: CHANGE_NEEDS_CONFIGURE_PERMISSION },
  ],
  [
    "a refusal, with the source named",
    answered(null, "providerUnreachable"),
    null,
    null,
    true,
    { kind: "error", sentence: "Cove could not reach StashDB. Select Refresh to try again." },
  ],
  [
    "an answer with no job and no refusal",
    answered(null),
    null,
    null,
    true,
    { kind: "error", sentence: RUN_WAS_NOT_STARTED },
  ],
  ["a job under way", answered("job-1"), UNDER_WAY, TICKED, false, null],
  ["a job that changed every scene", answered("job-1"), DONE, null, false, null],
  [
    "a job Whisparr refused a scene of",
    answered("job-1"),
    PARTLY,
    null,
    false,
    { kind: "warning", sentence: "1 scene monitored, 1 refused." },
  ],
  [
    "a job that skipped a scene",
    answered("job-1"),
    SKIPPED,
    null,
    false,
    { kind: "muted", sentence: "1 scene monitored, 1 excluded." },
  ],
  [
    "a search, whose result no card shows",
    answered("job-1", "none", { ...TICKED, verb: "search" }),
    { kind: "done", line: "Whisparr is searching for 2 scenes." },
    null,
    false,
    { kind: "muted", sentence: "Whisparr is searching for 2 scenes." },
  ],
])("%s", (_, press, run, running, nothing, outcome) => {
  expect(runningOf(press, run)).toEqual(running);
  expect(startedNothing(press)).toBe(nothing);
  expect(
    runOutcome(press, run, { provider: "StashDB", kind: "studio", entity: "this studio" }),
  ).toEqual(outcome);
});
