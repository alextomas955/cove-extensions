import { test } from "vitest";
import assert from "node:assert/strict";

import {
  buildRenameLibraryRefused,
  buildRenameLibraryResult,
  buildRenameLibraryStopped,
  buildRenameLibraryUnconfirmed,
} from "./renameLibraryBanner";
import type { LibraryRenameSummaryView, RenamerFileKind } from "../wire";

function summary(
  renamed: number,
  skipped = 0,
  failed = 0,
  stoppedForSpace: RenamerFileKind[] = [],
): LibraryRenameSummaryView {
  return { renamed, skipped, failed, stoppedForSpace, completedAtUtcTicks: 0, kinds: ["video"] };
}

test.each([
  ["a run states how many files it renamed", summary(1200), "Rename finished. 1200 files renamed."],
  ["one renamed file is one file", summary(1), "Rename finished. 1 file renamed."],
  [
    "skipped files are stated when there are some",
    summary(1200, 30),
    "Rename finished. 1200 files renamed, 30 skipped.",
  ],
  ["a skip alone is still stated", summary(0, 4), "Rename finished. No files renamed, 4 skipped."],
  ["a run with nothing to do says so", summary(0), "Rename finished. Nothing needed renaming."],
])("%s", (_name, given, text) =>
  assert.deepEqual(buildRenameLibraryResult(given), { kind: "success", text }),
);

test.each([
  [
    summary(1200, 30, 2),
    "Rename finished. 1200 files renamed, 30 skipped, 2 failed. Cove's log says why.",
  ],
  [summary(0, 0, 1), "Rename finished. No files renamed, 1 failed. Cove's log says why."],
])("a run with failed files reads as an error", (given, text) =>
  assert.deepEqual(buildRenameLibraryResult(given), { kind: "error", text }),
);

test("a kind that ran out of space reads as a stop, and keeps what it renamed", () =>
  assert.deepEqual(buildRenameLibraryResult(summary(12, 1, 0, ["video", "image"])), {
    kind: "error",
    text: "Rename stopped early: not enough free space for Videos, Images. 12 files renamed, 1 skipped. Files renamed before the stop stay renamed.",
  }));

test("a stop before the first rename says nothing about renamed files", () =>
  assert.deepEqual(buildRenameLibraryResult(summary(0, 0, 0, ["video"])), {
    kind: "error",
    text: "Rename stopped early: not enough free space for Videos. No files renamed.",
  }));

test("counts that could not be read claim no success, and offer a dry run", () =>
  assert.deepEqual(buildRenameLibraryResult(null), {
    kind: "warning",
    text: "Rename finished, but the number of renamed files couldn't be read. Do a dry run to see what's left.",
  }));

test("a rename refused before its job started says the library is untouched", () =>
  assert.equal(
    buildRenameLibraryRefused("403 forbidden"),
    "Couldn't rename: 403 forbidden. Nothing was changed; you can try again.",
  ));

test("a job that failed after starting says that files may be renamed", () =>
  assert.equal(
    buildRenameLibraryStopped("the job was cancelled"),
    "The rename stopped early: the job was cancelled. Some files may already be renamed. Do a dry run before you try again.",
  ));

test("a run the UI stopped watching claims nothing about what the job did", () =>
  assert.equal(
    buildRenameLibraryUnconfirmed("the job stopped reporting progress"),
    "Couldn't confirm the rename: the job stopped reporting progress. It may still be running, so check your library before trying again.",
  ));
