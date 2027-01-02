// @vitest-environment jsdom
import { expect, test } from "vitest";
import { render, screen } from "@testing-library/react";

import type { ConfirmLevel, PreviewItemView, PreviewSummary } from "../wire";
import { RenameQuestion } from "./RenameQuestion";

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

const renames = (count: number, over: Partial<PreviewItemView> = {}) =>
  Array.from({ length: count }, (_, i) => ({ ...RENAME_ITEM, ...over, fileId: i + 1 }));

const skipped = (status: string, fileId = 100): PreviewItemView =>
  ({
    ...RENAME_ITEM,
    fileId,
    status,
    newFullPath: RENAME_ITEM.oldFullPath,
  }) as PreviewItemView;

function ask(items: PreviewItemView[], over: Partial<PreviewSummary> = {}) {
  render(
    <RenameQuestion
      items={items}
      summary={{ volumePairs: [], confirmLevel: "light", inFlightPathOverflowCount: 0, ...over }}
      onConfirm={() => undefined}
      onCancel={() => undefined}
    />,
  );
  return {
    text: screen.getByRole("dialog").textContent,
    lines: screen.getAllByRole("paragraph").map((line) => line.textContent),
  };
}

// Written out by hand, and never computed with the module under test.
test.each([
  [0, "0 B"],
  [512, "512 B"],
  [5 * 1024 * 1024, "5.0 MB"],
  [700 * 1024 * 1024, "700 MB"],
  [1536 * 1024 * 1024, "1.5 GB"],
  [42 * 1024 * 1024 * 1024, "42 GB"],
])("a move of %i bytes to another drive reads as %s", (bytes, reads) => {
  const { lines } = ask([RENAME_ITEM], {
    volumePairs: [{ from: "D:", to: "E:", count: 1, bytes }],
    confirmLevel: "standard",
  });

  expect(lines).toContain(`1 item (${reads}) moves from D: to E:.`);
});

test.each<[ConfirmLevel, string]>([
  ["light", "You can undo this for 7 days."],
  ["standard", "You can undo this for 7 days."],
  [
    "heavy",
    "Files that move to another drive are copied, so this can take a long time. You can undo this for 7 days.",
  ],
])("the %s question ends with the undo", (confirmLevel, closing) => {
  expect(ask([RENAME_ITEM], { confirmLevel }).lines.at(-1)).toBe(closing);
});

// Written out by hand from `PreviewSummary`. A misspelled key reads `undefined`, and the warning
// would never appear.
const OVERFLOW_COUNT_WIRE_FIELD = "inFlightPathOverflowCount";

test("a cross-drive batch whose temporary copies will not fit says so before the user approves", () => {
  const { text } = ask([RENAME_ITEM], { [OVERFLOW_COUNT_WIRE_FIELD]: 3, confirmLevel: "standard" });

  expect(text).toContain("3 cannot be copied across drives");
  expect(text).toContain("Shorten the destination folder or the filename template for them.");
});

test("a batch whose temporary copies fit says nothing about them", () => {
  expect(ask([RENAME_ITEM]).text).not.toContain("cannot be copied across drives");
});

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

test.each(PLANNER_SKIP_STATUSES)(
  "a selection skipped entirely by %s says so and offers no rename",
  (status) => {
    const { text } = ask([skipped(status, 1), skipped(status, 2), skipped(status, 3)]);

    expect(text).toContain("3 skipped (");
    expect(screen.queryByRole("button", { name: "Rename" })).toBeNull();
    expect(screen.getByRole("button", { name: "Close" })).toBeTruthy();
  },
);

test("every planner skip status is inside the headline count, mixed with a rename", () => {
  const { text } = ask([RENAME_ITEM, ...PLANNER_SKIP_STATUSES.map((s, i) => skipped(s, 100 + i))]);

  expect(text).toContain("Rename 1 of 12 selected items?");
  expect(text).toContain("11 skipped: ");
});

test("a status this bundle does not know is counted rather than dropped", () => {
  // From a server newer than this bundle.
  const { lines } = ask([RENAME_ITEM, skipped("skipSomethingNewTheServerGrew")]);

  expect(lines).toContain("1 skipped: unrecognised reason (1).");
});

test.each([
  ["skipGated", "a required field is empty"],
  ["skipNotOrganized", "not organized"],
  ["skipKindOff", "this kind is excluded in Renamer's settings"],
])("%s names its own cause, alone and beside another", (status, reason) => {
  const pair = [skipped(status, 1), skipped(status, 2)];

  expect(ask(pair).lines).toContain(`2 skipped (${reason}).`);
});

test("several causes are each named with their count", () => {
  const { lines } = ask([skipped("skipGated", 1), skipped("skipGated", 2), skipped("skipTooLong")]);

  expect(lines).toContain("3 skipped: a required field is empty (2), path too long (1).");
});

test.each([
  [1, 0, "The selected item already has the right name."],
  [0, 1, "The selected item is skipped."],
  [2, 0, "Both selected items already have the right name."],
  [0, 3, "All 3 selected items are skipped."],
  [1, 1, "1 of the 2 selected items already has the right name. The other is skipped."],
  [2, 3, "2 of the 5 selected items already have the right name. The others are skipped."],
])("%i with the right name and %i skipped leave nothing to rename", (named, skips, sentence) => {
  const { lines } = ask([
    ...Array.from({ length: named }, (_, i) => skipped("noOp", i)),
    ...Array.from({ length: skips }, (_, i) => skipped("skipExcluded", named + i)),
  ]);

  expect(screen.getByRole("dialog", { name: "Nothing to rename" })).toBeTruthy();
  expect(lines[0]).toBe(sentence);
});

test.each([
  [
    1,
    "Some characters are removed or replaced in 1 name.",
    '1 file gets a number, such as "name (1)", because its name is taken.',
  ],
  [
    2,
    "Some characters are removed or replaced in 2 names.",
    '2 files get a number, such as "name (1)", because their names are taken.',
  ],
])("%i changed and numbered names are counted", (count, cleaned, numbered) => {
  const { lines } = ask(renames(count, { sanitized: true, suffixed: true }));

  expect(lines).toContain(cleaned);
  expect(lines).toContain(numbered);
});

test("the question reads from what blocks a file, through the moves and the names, to the undo", () => {
  const { lines } = ask(
    [{ ...RENAME_ITEM, sanitized: true, suffixed: true }, skipped("skipGated")],
    {
      inFlightPathOverflowCount: 1,
      volumePairs: [{ from: "D:", to: "E:", count: 1, bytes: 512 }],
      confirmLevel: "standard",
    },
  );

  expect(screen.getByRole("dialog", { name: "Rename 1 of 2 selected items?" })).toBeTruthy();
  expect(lines).toEqual([
    "1 cannot be copied across drives: the temporary copy's path would be too long. Shorten the destination folder or the filename template for it.",
    "1 item (512 B) moves from D: to E:.",
    "1 skipped (a required field is empty).",
    "Current name: raw.mkv",
    "New name: → Film.mkv",
    "Some characters are removed or replaced in 1 name.",
    '1 file gets a number, such as "name (1)", because its name is taken.',
    "You can undo this for 7 days.",
  ]);
});

test("a large selection names the first files and counts the others", () => {
  ask(renames(7));

  expect(screen.getByRole("heading", { name: "Files" })).toBeTruthy();
  const rows = screen.getAllByRole("listitem").map((row) => row.textContent);
  expect(rows).toHaveLength(6);
  expect(rows.at(-1)).toBe("… and 2 more.");
});
