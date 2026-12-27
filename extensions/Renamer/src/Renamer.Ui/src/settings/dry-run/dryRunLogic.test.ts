import { test } from "vitest";
import assert from "node:assert/strict";

import {
  assetHref,
  clampProgress,
  progressPercent,
  isFinalizing,
  formatEta,
  etaFromSamples,
  IN_FLIGHT_OVERFLOW_LABEL,
  inFlightOverflowLabel,
  shouldContinueWalk,
  rowsFooterText,
} from "./dryRunLogic";

// A walk stopped part-way: some rows accumulated, a cursor still live, and the last page having added
// nothing at all. `targetRows` is what the viewport and its prefetch window ask for at an unscrolled
// open. Each case below flips exactly one field, so the field it flipped is what decided the answer.
const STALLED_WALK = {
  loadedRows: 6,
  targetRows: 35,
  hasMore: true,
  loading: false,
  hasError: false,
} as const;

test.each([
  // The end of the library is the one honest reason to stop short of the target.
  [
    "a walk whose cursor has gone null does not continue, however few rows it loaded",
    { hasMore: false },
    false,
  ],
  ["a walk short of its row target continues", { loadedRows: 34 }, true],
  ["a walk that has reached its row target does not continue", { loadedRows: 35 }, false],
  ["a walk past its row target does not continue", { loadedRows: 36 }, false],
  ["a page already in flight does not continue", { loading: true }, false],
] as const)("%s", (_name, flipped, continues) => {
  assert.equal(shouldContinueWalk({ ...STALLED_WALK, ...flipped }), continues);
});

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

test("clampProgress guards absent/garbage/out-of-range into [0,1]", () => {
  assert.equal(clampProgress(undefined), 0);
  assert.equal(clampProgress(null), 0);
  assert.equal(clampProgress(NaN), 0);
  assert.equal(clampProgress(-0.2), 0);
  assert.equal(clampProgress(1.5), 1);
  assert.equal(clampProgress(0.42), 0.42);
});

test("progressPercent rounds a clamped fraction to a whole percent", () => {
  assert.equal(progressPercent(undefined), 0);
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

test("etaFromSamples is an EWMA of the rate; a warmed steady rate gives the plain projection", () => {
  // Two identical-rate pairs: the EWMA of a constant is that constant, 0.1/s over a remaining 0.4.
  const warmed = etaFromSamples([
    { timeMs: 0, progress: 0.4 },
    { timeMs: 1000, progress: 0.5 },
    { timeMs: 2000, progress: 0.6 },
  ]);
  assert.ok(warmed !== null && Math.abs(warmed - 4) < 1e-6);

  // Null guards: <2 samples (a rate needs two points), progress at the ends, no forward progress,
  // non-finite.
  assert.equal(etaFromSamples([]), null);
  assert.equal(etaFromSamples([{ timeMs: 0, progress: 0.5 }]), null);
  assert.equal(
    etaFromSamples([
      { timeMs: 0, progress: 0 },
      { timeMs: 1000, progress: 0 },
      { timeMs: 2000, progress: 0 },
    ]),
    null,
  ); // no forward progress
  assert.equal(
    etaFromSamples([
      { timeMs: 0, progress: 0.8 },
      { timeMs: 1000, progress: 0.9 },
      { timeMs: 2000, progress: 1 },
    ]),
    null,
  ); // latest at 1.0
  assert.equal(
    etaFromSamples([
      { timeMs: 0, progress: 0.5 },
      { timeMs: 1000, progress: 0.5 },
      { timeMs: 2000, progress: 0.5 },
    ]),
    null,
  ); // flat
});

test("etaFromSamples EWMA decays the cold-start rate instead of flashing a bogus slow ETA", () => {
  // A slow first pair (1% over 7.2s) then a fast steady rate. The EWMA pulls toward the fast rate
  // each poll, so the estimate is seconds rather than minutes, without dropping any samples.
  const samples = [
    { timeMs: 0, progress: 0.01 },
    { timeMs: 7200, progress: 0.02 }, // slow warmup pair
  ];
  for (let i = 1; i <= 8; i++) {
    samples.push({ timeMs: 7200 + i * 200, progress: Math.min(0.99, 0.02 + i * 0.1) }); // fast phase
  }
  const eta = etaFromSamples(samples);
  assert.ok(
    eta !== null && eta < 10,
    `expected a small ETA after the EWMA absorbs the fast rate, got ${eta}`,
  );

  // The first fast poll is the second rate, so it is shown, and the EWMA already leans toward the
  // fast rate by then.
  const early = etaFromSamples([
    { timeMs: 0, progress: 0.01 },
    { timeMs: 7200, progress: 0.02 }, // slow seed (rate #1)
    { timeMs: 7400, progress: 0.52 }, // one fast poll (rate #2 - now shown)
  ]);
  assert.ok(early !== null && early < 60, `expected under a minute once warmed, got ${early}`);
});

test("etaFromSamples withholds the estimate until it has two smoothed rates", () => {
  // One rate is the unsmoothed seed, so an estimate built on it alone would flash whatever the first
  // poll happened to measure.
  assert.equal(
    etaFromSamples([
      { timeMs: 0, progress: 0.2 },
      { timeMs: 1000, progress: 0.3 },
    ]),
    null,
  ); // 1 rate
  // A stalled step is not a rate, so three samples with one flat gap still hold only one rate.
  assert.equal(
    etaFromSamples([
      { timeMs: 0, progress: 0.2 },
      { timeMs: 1000, progress: 0.2 }, // flat - skipped, not a rate
      { timeMs: 2000, progress: 0.3 }, // rate #1 only
    ]),
    null,
  );
  // Two real rates, so an estimate is shown.
  assert.ok(
    etaFromSamples([
      { timeMs: 0, progress: 0.2 },
      { timeMs: 1000, progress: 0.3 },
      { timeMs: 2000, progress: 0.4 },
    ]) !== null,
  );
});

// The wire field name for the in-flight overflow flag, transcribed by hand from the
// `InFlightPathOverflow` member of `PreviewItemView` and `ScanRow`, camel-cased by the response
// serializer. Written out rather than read from the generated types, because a key spelled wrong
// reads `undefined`, so the badge would never render and nothing would fail.
const OVERFLOW_WIRE_FIELD = "inFlightPathOverflow";

test("a row the server flagged earns the overflow label, and an unflagged row earns none", () => {
  assert.equal(inFlightOverflowLabel({ [OVERFLOW_WIRE_FIELD]: true }), IN_FLIGHT_OVERFLOW_LABEL);
  assert.equal(inFlightOverflowLabel({ [OVERFLOW_WIRE_FIELD]: false }), null);
});

test("a row that arrives without the overflow field reads as unflagged, not as flagged", () => {
  // Both wire shapes declare the field, so this is the widened parameter type, not a server that
  // omits it. An absent field is `undefined`, and treating that as truthy would put a red pill on
  // every row of the dry-run table.
  assert.equal(inFlightOverflowLabel({}), null);
  assert.equal(inFlightOverflowLabel({ [OVERFLOW_WIRE_FIELD]: undefined }), null);
});

test.each([
  [
    "a finished walk states its total once, from the rows it actually loaded",
    { loaded: 5, total: 5, searching: false, complete: true, examined: 40 },
    "All 5 rows, in scan order",
  ],
  [
    "a finished search says the rows it states are the matching ones",
    { loaded: 5, total: 5, searching: true, complete: true, examined: 40 },
    "All 5 matching rows, in scan order",
  ],
  [
    "one row is one row",
    { loaded: 1, total: 1, searching: false, complete: true, examined: 40 },
    "All 1 row, in scan order",
  ],
  [
    "a finished walk prefers the rows it loaded over the count the scan predicted",
    { loaded: 7, total: 3, searching: false, complete: true, examined: 40 },
    "All 7 rows, in scan order",
  ],
  [
    "an unfinished walk keeps the denominator and the progress clause",
    { loaded: 2, total: 5, searching: false, complete: false, examined: 40 },
    "2 of 5 rows loaded, in scan order (by type, then by item). Checked 40 items so far…",
  ],
  [
    "an unfinished search drops the denominator, which only the whole scan has",
    { loaded: 2, total: 5, searching: true, complete: false, examined: 40 },
    "2 matching rows loaded, in scan order (by type, then by item). Checked 40 items so far…",
  ],
] as const)("%s", (_name, given, text) => {
  assert.equal(rowsFooterText(given), text);
});
