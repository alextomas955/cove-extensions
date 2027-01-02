/**
 * Every number comes from a `…Count` field. A `…Sample` holds only a few entries, so its length
 * would report a large undo as a small one.
 */

import type { LastBatchSummary, UndoResult } from "../wire";

// .NET ticks are 100 ns since 0001-01-01. The epoch offset in ticks is above the safe-integer
// range, so it is built from two factors.
const EPOCH_OFFSET_MS = 62135596800000;
const TICKS_PER_MS = 10000;
const TICKS_AT_EPOCH = EPOCH_OFFSET_MS * TICKS_PER_MS;

function ticksToEpochMs(ticks: number): number {
  return (ticks - TICKS_AT_EPOCH) / TICKS_PER_MS;
}

interface UndoPanelStatus {
  line: string;
  /** The number that the confirmation must quote. */
  remaining: number;
  /**
   * The server's retention window has ended. The rows may still be there, but an undo can no longer
   * be promised.
   */
  expired: boolean;
}

export type UndoFeedback = { kind: "success"; text: string } | { kind: "error"; text: string };

function plural(n: number, one: string, many: string): string {
  return n === 1 ? one : many;
}

function files(n: number): string {
  return `${n} ${plural(n, "file", "files")}`;
}

function formatDate(epochMs: number): string {
  return new Date(epochMs).toLocaleDateString(undefined, {
    day: "numeric",
    month: "long",
    year: "numeric",
  });
}

function relativeTime(epochMs: number, now: number): string {
  const diffMs = now - epochMs;
  const sec = Math.round(diffMs / 1000);
  if (sec < 45) return "just now";
  const min = Math.round(sec / 60);
  if (min < 60) return `${min} ${plural(min, "minute", "minutes")} ago`;
  const hr = Math.round(min / 60);
  if (hr < 24) return `${hr} ${plural(hr, "hour", "hours")} ago`;
  const day = Math.round(hr / 24);
  if (day === 1) return "yesterday";
  if (day <= 7) return `${day} days ago`;
  return new Date(epochMs).toLocaleDateString();
}

/** Null when there is no batch, or when every file in it is settled. */
export function buildUndoStatus(
  summary: LastBatchSummary | null | undefined,
  now: number,
): UndoPanelStatus | null {
  if (!summary?.hasBatch || summary.remainingCount <= 0) return null;

  const original = summary.count;
  const remaining = summary.remainingCount;
  const unrestorable = summary.unrestorableCount;
  const restored = original - remaining - unrestorable;

  const writtenAtMs = ticksToEpochMs(summary.writtenAtUtcTicks);
  // Stated by the server, because a copy of its retention window here would drift.
  const expiresAtMs = ticksToEpochMs(summary.expiresAtUtcTicks);
  const expired = now >= expiresAtMs;

  const parts: string[] = [];
  if (restored > 0 || unrestorable > 0) {
    parts.push(`${restored} of ${original} restored`, `${remaining} remaining`);
  } else {
    parts.push(files(original));
  }
  if (unrestorable > 0) {
    parts.push(`${unrestorable} could not be restored`);
  }
  parts.push(
    relativeTime(writtenAtMs, now),
    expired ? "undo expired" : `undo available until ${formatDate(expiresAtMs)}`,
  );

  return { line: parts.join(" · "), remaining, expired };
}

/** A warning is added to the sentence, because nothing else tells the user. */
export function buildUndoFeedback(result: UndoResult): UndoFeedback {
  const problemCount = result.failedCount + result.skippedCount;

  // The server promises a sample whenever its count is not zero. The fallbacks here and below keep
  // `undefined` out of the sentence.
  const firstWarning = result.warningSample.at(0)?.detail ?? "unknown detail";
  let warnings = "";
  if (result.warningCount === 1) warnings = ` 1 warning: ${firstWarning}.`;
  else if (result.warningCount > 1) {
    warnings = ` ${result.warningCount} warnings. First: ${firstWarning}.`;
  }

  if (problemCount === 0) {
    const restored = result.undone === 0 ? "No files" : files(result.undone);
    return {
      kind: warnings ? "error" : "success",
      text: `${restored} moved back.${warnings}`,
    };
  }

  const firstReason =
    result.failedSample.at(0)?.reason ?? result.skippedSample.at(0)?.reason ?? "unknown reason";

  if (result.undone > 0) {
    const problems =
      problemCount === 1
        ? `1 couldn't: ${firstReason}.`
        : `${problemCount} couldn't. First reason: ${firstReason}.`;
    return {
      kind: "error",
      text: `${files(result.undone)} moved back, but ${problems}${warnings}`,
    };
  }

  // A failed file can mean that putting it back did not fully work, so nothing is promised then.
  const unchanged = result.failedCount === 0 ? " Nothing was changed." : "";
  return { kind: "error", text: `Couldn't undo: ${firstReason}.${unchanged}` };
}

/**
 * For a reply that never arrived. Files may already have moved back, so it must not say that
 * nothing changed.
 */
export function buildUndoUnconfirmed(detail: string): UndoFeedback {
  return {
    kind: "error",
    text: `Couldn't confirm the undo: ${detail}. Some files may already be back, so check the last rename before you try again.`,
  };
}

/** For a refusal, which moved nothing. */
export function buildUndoRefused(detail: string): UndoFeedback {
  return { kind: "error", text: `Couldn't undo: ${detail}. Nothing was changed.` };
}
