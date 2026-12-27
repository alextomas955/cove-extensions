// @vitest-environment jsdom
import { test, afterEach } from "vitest";
import assert from "node:assert/strict";
import { createElement } from "react";
import { render, cleanup } from "@testing-library/react";

import { badgesFor, type Badgeable } from "./warningBadgeLogic";
import { WarningBadges } from "./WarningBadge";
import type { RenamerStatus } from "../../wire";

// Written out by hand, and not read from the module. `null` gets no badge.
const EXPECTED_LABEL: Record<RenamerStatus, string | null> = {
  rename: null,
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
  skipNoSpace: "Not enough free space",
  skipKindOff: "This kind is excluded in Renamer's settings",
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
  // From a server newer than this bundle. Cast, because the type says that it cannot arrive.
  const unknown = {
    status: "skipSomethingNew",
    bucket: "attention",
    suffixed: false,
    sanitized: false,
  } as unknown as Badgeable;
  assert.deepEqual(badgesFor(unknown), [{ label: "Unrecognised status", variant: "amber" }]);
});

afterEach(cleanup);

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
  // The flag alone decides, whatever the status is.
  const eitherSide: RenamerStatus[] = ["rename", "skipExcluded"];
  for (const status of eitherSide) {
    const badges = badgesFor(row(status, { inFlightPathOverflow: true }));
    const last = badges[badges.length - 1];
    assert.ok(last, `expected at least one badge, status ${status}`);
    assert.equal(last.variant, "red", `status ${status}`);
    assert.equal(last.label, "Too long to copy across drives", `status ${status}`);
  }
});
