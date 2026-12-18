import { expect, test } from "vitest";

import type { SetupCheckItem, SetupCheckKind, SetupCheckState, SetupFailureReason } from "../wire";
import { setupSteps } from "./setupStatusLogic";

function check(
  kind: SetupCheckKind,
  state: SetupCheckState,
  reason: SetupFailureReason | null = null,
): SetupCheckItem {
  return { kind, state, subject: null, reason, agreement: null };
}

const RENAMING_ON = check("renaming", "failed", "renamingOn");
const MONITOR_OFF = check("monitorNewItems", "warning", "monitorNewItemsOff");

test.each([
  {
    reading: "no reading, while no connection is stored",
    items: [],
    expected: { connect: "current", webhook: "upcoming", checks: "upcoming", left: 3 },
  },
  {
    reading: "a connection that fails, with every later check not run",
    items: [
      check("connection", "failed", "keyRejected"),
      check("rootFolders", "notRun"),
      check("callback", "notRun"),
    ],
    expected: { connect: "current", webhook: "upcoming", checks: "upcoming", left: 3 },
  },
  {
    reading: "a missing webhook beside a failed setting, which waits for the webhook",
    items: [
      check("connection", "passed"),
      RENAMING_ON,
      check("callback", "failed", "notRegistered"),
    ],
    expected: { connect: "done", webhook: "current", checks: "upcoming", left: 2 },
  },
  {
    reading: "a registered webhook and a failed setting",
    items: [check("connection", "passed"), RENAMING_ON, check("callback", "passed"), MONITOR_OFF],
    expected: { connect: "done", webhook: "done", checks: "current", left: 1 },
  },
  {
    reading: "every check passed or warns",
    items: [check("connection", "passed"), check("callback", "passed"), MONITOR_OFF],
    expected: { connect: "done", webhook: "done", checks: "done", left: 0 },
  },
])("$reading puts each step where the reading leaves it", ({ items, expected }) => {
  const { outstanding: _, ...steps } = setupSteps(items);
  expect(steps).toEqual(expected);
});

test("the checks step lists what fails, then what warns, and neither the connection nor the webhook", () => {
  const { outstanding } = setupSteps([
    check("connection", "passed"),
    MONITOR_OFF,
    check("metadataSource", "passed"),
    RENAMING_ON,
    check("libraryWritable", "notRun"),
    check("callback", "failed", "notRegistered"),
  ]);

  expect(outstanding).toEqual([RENAMING_ON, MONITOR_OFF]);
});
