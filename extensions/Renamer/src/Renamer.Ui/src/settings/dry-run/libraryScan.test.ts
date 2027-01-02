import { test } from "vitest";
import assert from "node:assert/strict";

import {
  assetHref,
  progressPercent,
  isFinalizing,
  formatEta,
  inFlightOverflowLabel,
  shouldContinueWalk,
  rowsFooterText,
} from "./libraryScan";

// A walk that stopped part way: a live cursor, and a last page that added nothing. Each case
// changes one field.
const STALLED_WALK = {
  loadedRows: 6,
  targetRows: 35,
  hasMore: true,
  loading: false,
  hasError: false,
} as const;

test.each([
  [
    "a walk whose cursor has gone null does not continue, however few rows it loaded",
    { hasMore: false },
    false,
  ],
  ["a walk short of its row target continues", { loadedRows: 34 }, true],
  ["a walk that has reached its row target does not continue", { loadedRows: 35 }, false],
  ["a walk past its row target does not continue", { loadedRows: 36 }, false],
  ["a page already in flight does not continue", { loading: true }, false],
] as const)("%s", (_name, flipped, continues) =>
  assert.equal(shouldContinueWalk({ ...STALLED_WALK, ...flipped }), continues),
);

test("assetHref maps each kind to its detail-route segment with the numeric id", () => {
  assert.equal(assetHref("video", 123), "/video/123");
  assert.equal(assetHref("image", 7), "/image/7");
  assert.equal(assetHref("audio", 42), "/audio/42");
  assert.equal(assetHref("text", 9), "/text/9");
});

test("assetHref returns null for a missing/zero/negative id → plain-text fallback, no dead link", () => {
  assert.equal(assetHref("video", 0), null);
  assert.equal(assetHref("video", undefined), null);
  assert.equal(assetHref("video", -1), null);
});

test("progressPercent rounds a fraction to a whole percent, and keeps a bad one inside the bar", () => {
  assert.equal(progressPercent(undefined), 0);
  assert.equal(progressPercent(null), 0);
  assert.equal(progressPercent(NaN), 0);
  assert.equal(progressPercent(0.42), 42);
  assert.equal(progressPercent(0.999), 100);
  assert.equal(progressPercent(1.5), 100);
  assert.equal(progressPercent(-0.2), 0);
});

test("isFinalizing is true only in the 0.99-cap window, not at a genuine 1.0", () => {
  assert.equal(isFinalizing(0.99), true);
  assert.equal(isFinalizing(0.995), true);
  assert.equal(isFinalizing(1), false);
  assert.equal(isFinalizing(0.5), false);
  assert.equal(isFinalizing(undefined), false);
});

test("formatEta renders seconds/minutes/hours, null when there's nothing to show", () => {
  assert.equal(formatEta(null), null);
  assert.equal(formatEta(-5), null);
  assert.equal(formatEta(40), "~40s left");
  assert.equal(formatEta(90), "~2m left");
  assert.equal(formatEta(3700), "~1h left");
});

// Written out by hand from `PreviewItemView` and `ScanRow`. A misspelled key reads `undefined`, and
// the badge would never appear.
const OVERFLOW_WIRE_FIELD = "inFlightPathOverflow";

test("a row the server flagged earns the overflow label, and an unflagged row earns none", () => {
  assert.equal(
    inFlightOverflowLabel({ [OVERFLOW_WIRE_FIELD]: true }),
    "Too long to copy across drives",
  );
  assert.equal(inFlightOverflowLabel({ [OVERFLOW_WIRE_FIELD]: false }), null);
});

test("a row that arrives without the overflow field reads as unflagged, not as flagged", () => {
  // `undefined` must not count as true, or every row would get a red badge.
  assert.equal(inFlightOverflowLabel({}), null);
  assert.equal(inFlightOverflowLabel({ [OVERFLOW_WIRE_FIELD]: undefined }), null);
});

test.each([
  [
    "a finished walk states its total once, from the rows it actually loaded",
    { loaded: 5, total: 5, searching: false, complete: true, examined: 40 },
    "All 5 rows",
  ],
  [
    "a finished search says the rows it states are the matching ones",
    { loaded: 5, total: 5, searching: true, complete: true, examined: 40 },
    "All 5 matching rows",
  ],
  [
    "one row is one row",
    { loaded: 1, total: 1, searching: false, complete: true, examined: 40 },
    "1 row",
  ],
  [
    "one matching row is one matching row",
    { loaded: 1, total: 5, searching: true, complete: true, examined: 40 },
    "1 matching row",
  ],
  ["no rows", { loaded: 0, total: 0, searching: false, complete: true, examined: 40 }, "0 rows"],
  [
    "no matching rows",
    { loaded: 0, total: 5, searching: true, complete: true, examined: 40 },
    "0 matching rows",
  ],
  [
    "a finished walk prefers the rows it loaded over the count the scan predicted",
    { loaded: 7, total: 3, searching: false, complete: true, examined: 40 },
    "All 7 rows",
  ],
  [
    "an unfinished walk keeps the denominator and the progress clause",
    { loaded: 2, total: 5, searching: false, complete: false, examined: 40 },
    "2 of 5 rows loaded. Checked 40 items so far.",
  ],
  [
    "an unfinished search drops the denominator, which only the whole scan has",
    { loaded: 2, total: 5, searching: true, complete: false, examined: 40 },
    "2 matching rows loaded. Checked 40 items so far.",
  ],
] as const)("%s", (_name, given, text) => assert.equal(rowsFooterText(given), text));
