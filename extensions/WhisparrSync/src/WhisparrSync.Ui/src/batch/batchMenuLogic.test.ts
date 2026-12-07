import { test, expect } from "vitest";

import { BATCH_MENU_ROWS } from "./batchMenuLogic";

test("offers five rows, safest first and the row that changes future acceptance last", () => {
  expect(BATCH_MENU_ROWS.map((row) => row.verb)).toEqual([
    "add",
    "monitor",
    "unmonitor",
    "search",
    "exclude",
  ]);
});
