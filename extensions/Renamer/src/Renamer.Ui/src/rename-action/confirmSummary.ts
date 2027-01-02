import { STATUS_LABELS } from "../common/lib/statusLabels";
import type { PreviewItemView } from "../wire";

const SIZE_UNITS = ["B", "KB", "MB", "GB", "TB"] as const;

export function formatSize(bytes: number): string {
  let value = Math.max(0, bytes);
  let unit = 0;
  while (value >= 1024 && unit < SIZE_UNITS.length - 1) {
    value /= 1024;
    unit += 1;
  }
  // One decimal below 10, so that a 1.5 GB move does not read as 2 GB.
  if (unit === 0) return `${Math.round(value)} ${SIZE_UNITS[unit]}`;
  return value >= 10
    ? `${Math.round(value)} ${SIZE_UNITS[unit]}`
    : `${value.toFixed(1)} ${SIZE_UNITS[unit]}`;
}

interface SkipTally {
  kinds: { reason: string; count: number }[];
  unclassified: number;
}

function tallySkips(items: PreviewItemView[]): SkipTally {
  const tally = new Map<string, number>();
  // A status from a server newer than this bundle has no label. It still counts, because the user
  // approves the rename on this number.
  let unclassified = 0;
  for (const { status } of items) {
    if (status === "rename" || status === "move" || status === "noOp") continue;
    if (status in STATUS_LABELS) tally.set(status, (tally.get(status) ?? 0) + 1);
    else unclassified += 1;
  }
  // In the order of the labels, so that the same selection always gives the same sentence.
  const kinds = Object.entries(STATUS_LABELS).flatMap(([status, label]) => {
    const count = tally.get(status) ?? 0;
    return count > 0 ? [{ reason: label.charAt(0).toLowerCase() + label.slice(1), count }] : [];
  });
  return { kinds, unclassified };
}

/** Null when nothing is skipped. An item that already has its name is not a skip. */
export function skipSentence(items: PreviewItemView[]): string | null {
  const { kinds, unclassified } = tallySkips(items);
  const skipped = kinds.reduce((sum, kind) => sum + kind.count, 0) + unclassified;
  if (skipped === 0) return null;
  const onlyKind = kinds.length === 1 ? kinds[0] : undefined;
  if (onlyKind && unclassified === 0) return `${skipped} skipped (${onlyKind.reason}).`;
  const reasons = kinds.map((kind) => `${kind.reason} (${kind.count})`);
  if (unclassified > 0) reasons.push(`unrecognised reason (${unclassified})`);
  return `${skipped} skipped: ${reasons.join(", ")}.`;
}
