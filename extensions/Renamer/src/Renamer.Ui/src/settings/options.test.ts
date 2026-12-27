import { test } from "vitest";
import assert from "node:assert/strict";

import { destinationPicker } from "./options";

const LIBRARY_PATHS = ["C:/Videos", "/data"];

test.each([
  // A stored root is compared with a later reading of Cove's library paths, which can spell it
  // differently. A miss skips the rule.
  ["a stored root names its library path", "C:/Videos", LIBRARY_PATHS, "C:/Videos"],
  ["a stored root in the other slash style names it too", "C:\\Videos", LIBRARY_PATHS, "C:/Videos"],
  ["a trailing separator on the stored root is forgiven", "C:/Videos/", LIBRARY_PATHS, "C:/Videos"],
  ["both differences at once are forgiven", "C:\\Videos\\", LIBRARY_PATHS, "C:/Videos"],
  ["a POSIX root is matched through its trailing separator", "/data/", LIBRARY_PATHS, "/data"],
  [
    "a trailing separator on the library path side is forgiven too",
    "C:/Videos",
    ["C:/Videos/"],
    "C:/Videos/",
  ],
  // This page cannot know whether Cove's file system ignores case.
  [
    "case is not forgiven, so the panel never invents a case rule the host may not share",
    "c:/videos",
    ["C:/Videos"],
    undefined,
  ],
  ["a root naming no library path resolves to undefined", "D:/Elsewhere", ["C:/Videos"], undefined],
] as const)("%s", (_name, stored, libraryPaths, named) => {
  const { chosen, stale } = destinationPicker(stored, {
    paths: libraryPaths,
    loading: false,
    failed: false,
  });
  assert.equal(chosen, named);
  assert.equal(stale, named === undefined);
});
