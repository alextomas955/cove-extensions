import { test } from "vitest";
import assert from "node:assert/strict";

import { buildConfirmSummary } from "./confirmSummaryLogic";
import type { ConfirmLevel, PreviewItemView, PreviewSummary } from "../wire";

const RENAME_ITEM: PreviewItemView = {
  fileId: 1,
  oldFullPath: "/lib/raw.mkv",
  newFullPath: "/lib/Film.mkv",
  status: "rename",
  newBasename: "Film.mkv",
  reason: null,
  suffixed: false,
  sanitized: false,
  inFlightPathOverflow: false,
};

function summary(overrides: Partial<PreviewSummary> = {}): PreviewSummary {
  return {
    volumePairs: [],
    confirmLevel: "light",
    inFlightPathOverflowCount: 0,
    ...overrides,
  };
}

// Written out by hand, and never computed with the module under test.
const SIZE_CASES: readonly { bytes: number; reads: string }[] = [
  { bytes: 0, reads: "0 B" },
  { bytes: 512, reads: "512 B" },
  { bytes: 5 * 1024 * 1024, reads: "5.0 MB" },
  { bytes: 700 * 1024 * 1024, reads: "700 MB" },
  { bytes: 1536 * 1024 * 1024, reads: "1.5 GB" },
  { bytes: 42 * 1024 * 1024 * 1024, reads: "42 GB" },
];

for (const { bytes, reads } of SIZE_CASES) {
  test(`a cross-drive batch of ${bytes} bytes reads as ${reads}`, () => {
    const { message } = buildConfirmSummary(
      [RENAME_ITEM],
      summary({
        volumePairs: [{ from: "D:", to: "E:", count: 1, bytes }],
        confirmLevel: "standard",
      }),
    );
    assert.ok(
      message.includes(`↪ 1 item (${reads}) moves from D: to E:.`),
      `the blast line did not read as ${reads}. Full text:
${message}`,
    );
  });
}

const CONFIRM_LEVELS: readonly (ConfirmLevel | undefined)[] = [
  "light",
  "standard",
  "heavy",
  undefined,
];

for (const level of CONFIRM_LEVELS) {
  test(`the ${level ?? "summary-less"} question promises the undo every rename records`, () => {
    const { message, willRenameCount } = buildConfirmSummary(
      [RENAME_ITEM],
      level === undefined ? undefined : summary({ confirmLevel: level }),
    );
    assert.equal(willRenameCount, 1);
    assert.match(message, /You can undo this afterwards\./);
  });
}

// Written out by hand from `PreviewSummary`. A misspelled key reads `undefined`, and the warning
// would never appear.
const OVERFLOW_COUNT_WIRE_FIELD = "inFlightPathOverflowCount";

test("a cross-drive batch whose temporary copies will not fit says so before the user approves", () => {
  const { message } = buildConfirmSummary(
    [RENAME_ITEM],
    summary({ [OVERFLOW_COUNT_WIRE_FIELD]: 3, confirmLevel: "standard" }),
  );

  assert.match(message, /⚠ 3 cannot be copied across drives/);
  assert.match(message, /Shorten the destination folder or the filename template/);
});

for (const [name, given] of [
  ["a zero count", summary()],
  ["no summary", undefined],
] as const) {
  test(`a batch with ${name} says nothing about an overflow`, () => {
    const { message } = buildConfirmSummary([RENAME_ITEM], given);
    assert.doesNotMatch(message, /cannot be copied across drives/);
  });
}

// Written out by hand from the statuses that `Planner/RenamerPlanner.cs` gives. The others come
// only from the rename itself. A status that is not counted makes the number the user approves too
// low.
const PLANNER_SKIP_STATUSES = [
  "skipGated",
  "skipNotOrganized",
  "skipKindOff",
  "skipCollision",
  "skipExcluded",
  "skipRuleTimedOut",
  "skipMissingSource",
  "skipUnanchored",
  "skipRootMissing",
  "skipNotAllowed",
  "skipTooLong",
] as const;

const skipped = (status: string): PreviewItemView =>
  ({ ...RENAME_ITEM, status, newFullPath: RENAME_ITEM.oldFullPath }) as PreviewItemView;

for (const status of PLANNER_SKIP_STATUSES) {
  test(`a selection skipped entirely by ${status} says so before the user approves`, () => {
    const { message, willRenameCount } = buildConfirmSummary(
      [skipped(status), skipped(status), skipped(status)],
      summary(),
    );

    assert.equal(willRenameCount, 0);
    assert.match(message, /⚠ 3 skipped/);
  });
}

test("every planner skip status is inside the headline count, mixed with a rename", () => {
  const items = [RENAME_ITEM, ...PLANNER_SKIP_STATUSES.map((s) => skipped(s))];
  const { message, willRenameCount } = buildConfirmSummary(items, summary());

  assert.equal(willRenameCount, 1);
  assert.match(message, /⚠ 11 skipped/);
});

test("a status this bundle does not know is counted rather than dropped", () => {
  // From a server newer than this bundle.
  const { message } = buildConfirmSummary(
    [RENAME_ITEM, skipped("skipSomethingNewTheServerGrew")],
    summary(),
  );

  assert.match(message, /⚠ 1 skipped/);
});

test("a single-kind skip still collapses to the compact reason form", () => {
  const { message } = buildConfirmSummary(
    [RENAME_ITEM, skipped("skipExcluded"), skipped("skipExcluded")],
    summary(),
  );

  assert.match(message, /⚠ 2 skipped \(an exclude rule matched\)\./);
});

test.each([
  ["skipGated", "needs a required field"],
  ["skipNotOrganized", "not organized"],
  ["skipKindOff", "this kind is excluded in Renamer's settings"],
])("%s names its own cause, alone and beside another", (status, reason) => {
  const alone = buildConfirmSummary([skipped(status), skipped(status)], summary());
  assert.ok(alone.message.includes(`⚠ 2 skipped (${reason}).`), alone.message);

  const mixed = buildConfirmSummary(
    [skipped(status), skipped(status), skipped("skipTooLong")],
    summary(),
  );
  assert.ok(
    mixed.message.includes(`⚠ 3 skipped: ${reason} (2), path too long (1).`),
    mixed.message,
  );
});

test.each([
  [1, "The selected item is skipped or already named correctly."],
  [2, "All 2 selected items are skipped or already named correctly."],
])("a selection of %i with nothing to rename says so", (count, sentence) => {
  const items = Array.from({ length: count }, () => skipped("skipExcluded"));
  const { title, message } = buildConfirmSummary(items, summary());

  assert.equal(title, "Nothing to rename");
  assert.ok(message.startsWith(sentence), message);
});

test("the question counts the items, and each example puts the new name under the old one", () => {
  const { title, message } = buildConfirmSummary([RENAME_ITEM, skipped("skipGated")], summary());

  assert.equal(title, "Rename 1 of 2 selected items?");
  assert.equal(
    message,
    "⚠ 1 skipped (needs a required field).\n\n" +
      "Examples:\nraw.mkv\n→ Film.mkv\n\n" +
      "You can undo this afterwards.",
  );
});
