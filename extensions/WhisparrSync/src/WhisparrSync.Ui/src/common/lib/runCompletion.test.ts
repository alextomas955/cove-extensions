import { expect, test } from "vitest";

import type { BulkJobState } from "../../wire";
import { pollDelayMs, runHasStopped } from "./runCompletion";

// Transcribed by hand from the wire enum. A list computed from the module it checks would agree
// with itself whatever it says.
const STATES: BulkJobState[] = ["pending", "running", "completed", "failed", "cancelled"];

// A run that failed or was cancelled may have acted on part of the selection before it stopped, so
// what it changed is read again for those too.
test("a run is stopped in every state that is not pending or running", () => {
  expect(STATES.filter(runHasStopped)).toEqual(["completed", "failed", "cancelled"]);
});

test("the wait grows with each ask and settles at a ceiling", () => {
  expect([1, 2, 3, 4].map(pollDelayMs)).toEqual([500, 1000, 2000, 4000]);
  expect(pollDelayMs(20)).toBe(4000);
});
