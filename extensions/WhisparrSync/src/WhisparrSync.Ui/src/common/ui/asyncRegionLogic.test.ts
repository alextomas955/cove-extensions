import { expect, test } from "vitest";

import { deriveAsyncRegionState } from "./asyncRegionLogic";

// A refresh keeps the content on screen, and a refresh that failed says so over it.
test.each([
  [{ reading: true, failed: false, hasContent: false }, "reading", false],
  [{ reading: true, failed: false, hasContent: true }, "content", false],
  [{ reading: false, failed: false, hasContent: false }, "empty", false],
  [{ reading: false, failed: false, hasContent: true }, "content", false],
  [{ reading: false, failed: true, hasContent: false }, "failed", false],
  [{ reading: false, failed: true, hasContent: true }, "content", true],
  [{ reading: true, failed: true, hasContent: true }, "content", false],
] as const)("the read %o draws as %s, with an outage: %s", (read, status, outage) => {
  expect(deriveAsyncRegionState(read)).toEqual({ status, outage });
});
