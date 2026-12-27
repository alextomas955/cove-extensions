// @vitest-environment jsdom
import { test, afterEach } from "vitest";
import assert from "node:assert/strict";
import { createElement } from "react";
import { render, cleanup } from "@testing-library/react";

import { badgesFor, type Badgeable } from "./warningBadgeLogic";
import { WarningBadges } from "./WarningBadge";
import type { RenamerStatus } from "../../wire";

// Every status the wire can carry, keyed by the server's `RenamerStatus`, with the label a user reads
// for it, written out rather than read from the module's own map. `null` earns no badge.
const EXPECTED_LABEL: Record<RenamerStatus, string | null> = {
  rename: null, // the rename is happening; there is nothing to warn about
  move: null,
  noOp: "No change needed",
  skipGated: "Needs a required field",
  skipNotOrganized: "Not organized",
  skipCollision: "Name conflict",
  skipExcluded: "An exclude rule matched",
  skipRuleTimedOut: "A regex rule timed out",
  skipLocked: "File in use",
  skipMissingSource: "File missing on disk",
  failed: "Failed and rolled back",
  skipUnanchored: "File is outside your Cove library",
  skipRootMissing: "The rule's destination folder is not available",
  skipNotAllowed: "Destination outside its own root",
  skipTooLong: "Path too long",
  skipPermissionDenied: "Permission denied",
  skipVerifyFailed: "Copy did not verify",
  skipCancelled: "Cancelled",
  // the batch runner assigns this at move time, so no row a badge is drawn for can carry it
  skipNoSpace: null,
  // a dry run leaves an excluded kind out of its walk
  skipKindOff: null,
};

function row(status: RenamerStatus, flags: Partial<Badgeable> = {}): Badgeable {
  return {
    status,
    bucket: status === "rename" || status === "move" ? "willChange" : "attention",
    suffixed: false,
    sanitized: false,
    inFlightPathOverflow: false,
    ...flags,
  };
}

function labels(item: Badgeable): string[] {
  return badgesFor(item).map((b) => b.label);
}

test("every status earns the label transcribed for it, and no other", () => {
  for (const [status, expected] of Object.entries(EXPECTED_LABEL)) {
    assert.deepEqual(
      labels(row(status as RenamerStatus)),
      expected === null ? [] : [expected],
      status,
    );
  }
});

test("a skipped row's variant marks whether the user lost the file or only the rename", () => {
  assert.deepEqual(badgesFor(row("noOp")), [{ label: "No change needed", variant: "gray" }]);
  assert.deepEqual(badgesFor(row("skipExcluded")), [
    { label: "An exclude rule matched", variant: "amber" },
  ]);
  assert.deepEqual(badgesFor(row("failed")), [{ label: "Failed and rolled back", variant: "red" }]);
});

test("an acting row reports what the planner had to change about its name", () => {
  assert.deepEqual(labels(row("rename", { suffixed: true })), ["Numbered to avoid a clash"]);
  assert.deepEqual(labels(row("move", { sanitized: true })), ["Cleaned for the filesystem"]);
  assert.deepEqual(labels(row("rename", { suffixed: true, sanitized: true })), [
    "Numbered to avoid a clash",
    "Cleaned for the filesystem",
  ]);
});

test("a skipped row never claims its name was cleaned, because nothing ran", () => {
  for (const status of ["noOp", "skipGated", "skipCollision", "skipLocked"] as const) {
    assert.deepEqual(labels(row(status, { suffixed: true, sanitized: true })), [
      EXPECTED_LABEL[status],
    ]);
  }
});

test("a status this bundle was never built for is surfaced, not hidden and not thrown", () => {
  // Reachable only against a newer server than the bundle: a locally rebuilt DLL meeting a stale
  // bundle. Cast because the whole point is a value the type says cannot arrive.
  const unknown = {
    status: "skipSomethingNew",
    bucket: "attention",
    suffixed: false,
    sanitized: false,
  } as unknown as Badgeable;
  assert.deepEqual(badgesFor(unknown), [{ label: "Unrecognised status", variant: "amber" }]);
});

afterEach(cleanup);

// What `WarningBadges` puts on screen for `item`: the text of each pill in order, and whether it
// rendered anything at all. A pill carries no role of its own, so they are read off the probe the
// component is mounted inside rather than queried.
function renderBadges(item: Badgeable): { labels: string[]; empty: boolean } {
  const { container, unmount } = render(
    createElement("div", { "data-probe": "" }, createElement(WarningBadges, { item })),
  );

  const probe = container.querySelector("[data-probe]");
  const pills = probe?.firstElementChild?.children ?? [];
  const result = {
    labels: [...pills].map((pill) => pill.textContent.trim()),
    empty: probe?.childNodes.length === 0,
  };
  unmount();
  return result;
}

test("WarningBadges renders exactly the labels this module derives", () => {
  for (const status of Object.keys(EXPECTED_LABEL) as RenamerStatus[]) {
    const item = row(status, { suffixed: true, sanitized: true });
    assert.deepEqual(renderBadges(item).labels, labels(item), status);
  }
});

test("a row with nothing to warn about renders no pill at all", () => {
  assert.equal(renderBadges(row("rename")).empty, true);
});

test("the overflow badge is appended whatever the status, because the server sets it deliberately", () => {
  // Re-testing the status here would let a flag the server did set go unrendered if the two vocabularies
  // ever drifted, so the flag alone decides.
  const eitherSide: RenamerStatus[] = ["rename", "skipExcluded"];
  for (const status of eitherSide) {
    const badges = badgesFor(row(status, { inFlightPathOverflow: true }));
    const last = badges[badges.length - 1];
    assert.ok(last, `expected at least one badge, status ${status}`);
    assert.equal(last.variant, "red", `status ${status}`);
    assert.equal(last.label, "Too long to copy across drives", `status ${status}`);
  }
});

// The statuses a scanned row can carry, copied from `Planner/RenamerPlanner.cs`. The rest are set at
// move time, by the batch runner, only in the run log, or only for a selection.
const SCAN_ROW_CARRIES: Record<RenamerStatus, boolean> = {
  rename: true,
  move: true,
  noOp: true,
  skipCollision: true,
  skipExcluded: true,
  skipRuleTimedOut: true,
  skipGated: true,
  skipNotOrganized: true,
  skipMissingSource: true,
  skipNotAllowed: true,
  skipRootMissing: true,
  skipTooLong: true,
  skipUnanchored: true,
  // Execution/MoveOutcome.cs, at move time
  skipLocked: false,
  skipCancelled: false,
  skipPermissionDenied: false,
  skipVerifyFailed: false,
  // Execution/RenamerExecutor.cs, after a disk move whose DB save was rolled back
  failed: false,
  // Jobs/RenameRunner.cs, reported through the run log and never becoming an item result
  skipNoSpace: false,
  // Api/ScanEndpoints.cs drops a disabled kind before the walk, so only a selection meets it
  skipKindOff: false,
};

// An attention row's new-name cell is empty, so its badge is the only reason it shows.
test("every attention status a scanned row can carry earns a badge", () => {
  const silent = (Object.keys(SCAN_ROW_CARRIES) as RenamerStatus[])
    .filter((status) => SCAN_ROW_CARRIES[status])
    .filter((status) => row(status).bucket === "attention")
    .filter((status) => badgesFor(row(status)).length === 0);

  assert.deepEqual(silent, []);
});
