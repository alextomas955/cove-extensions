/**
 * The window.confirm summary a real-selection `/preview` is worded into. The warning taxonomy comes
 * from each item's `status` plus the additive `suffixed` and `sanitized` flags the planner sets.
 */

import { basename } from "../common/lib/pathLogic";
import { STATUS_LABELS } from "../common/lib/statusLabelsLogic";
import type { ConfirmLevel, PreviewItemView, PreviewSummary } from "../wire";

const SAMPLE_LIMIT = 5;

const SIZE_UNITS = ["B", "KB", "MB", "GB", "TB"] as const;

function formatSize(bytes: number): string {
  let value = Math.max(0, bytes);
  let unit = 0;
  while (value >= 1024 && unit < SIZE_UNITS.length - 1) {
    value /= 1024;
    unit += 1;
  }
  // Bytes are whole. Above that, one decimal below 10 so a 1.5 GB move doesn't read as "2 GB", and
  // whole numbers above, where a tenth is noise next to the count it sits beside.
  if (unit === 0) return `${Math.round(value)} ${SIZE_UNITS[unit]}`;
  return value >= 10
    ? `${Math.round(value)} ${SIZE_UNITS[unit]}`
    : `${value.toFixed(1)} ${SIZE_UNITS[unit]}`;
}

/** One blast-radius line per cross-volume pair. A same-drive batch has no `volumePairs`. */
function buildBlastLines(summary?: PreviewSummary): string[] {
  return (summary?.volumePairs ?? []).map(
    (p) =>
      `↪ ${p.count} item${plural(p.count)} (${formatSize(p.bytes)}) move${p.count === 1 ? "s" : ""} from ${p.from} to ${p.to}.`,
  );
}

function confirmCallToAction(level: ConfirmLevel): string {
  const reversibility = `You can undo this afterwards.`;
  switch (level) {
    case "heavy":
      return (
        `This is a LARGE cross-drive move. Files will be COPIED across drives, which can take a while. ` +
        `Click OK only if you are sure; Cancel to stop. ${reversibility}`
      );
    case "standard":
      return `This moves files across drives. Click OK to proceed, or Cancel to stop. ${reversibility}`;
    default:
      return `Click OK to rename, or Cancel to stop. ${reversibility}`;
  }
}

function plural(n: number): string {
  return n === 1 ? "" : "s";
}

interface SkipTally {
  kinds: { reason: string; count: number }[];
  unclassified: number;
}

function tallySkips(items: PreviewItemView[]): SkipTally {
  const tally = new Map<string, number>();
  // A status the server grew after this bundle shipped has no label. It is still counted, because the
  // user approves a rename on this number.
  let unclassified = 0;
  for (const { status } of items) {
    if (status === "rename" || status === "move" || status === "noOp") continue;
    if (status in STATUS_LABELS) tally.set(status, (tally.get(status) ?? 0) + 1);
    else unclassified += 1;
  }
  // Read in the labels' declaration order, never the tally's - that one follows the order the items
  // happened to arrive in, which would let the same selection word its sentence differently twice.
  const kinds = Object.entries(STATUS_LABELS).flatMap(([status, label]) => {
    const count = tally.get(status) ?? 0;
    return count > 0 ? [{ reason: label.charAt(0).toLowerCase() + label.slice(1), count }] : [];
  });
  return { kinds, unclassified };
}

function skipLine({ kinds, unclassified }: SkipTally): string | null {
  const skipped = kinds.reduce((sum, kind) => sum + kind.count, 0) + unclassified;
  if (skipped === 0) return null;
  const onlyKind = kinds.length === 1 ? kinds[0] : undefined;
  if (onlyKind && unclassified === 0) return `⚠ ${skipped} skipped (${onlyKind.reason}).`;
  const reasons = kinds.map((kind) => `${kind.reason} (${kind.count})`);
  if (unclassified > 0) reasons.push(`unrecognised reason (${unclassified})`);
  return `⚠ ${skipped} skipped: ${reasons.join(", ")}.`;
}

function warningLines(
  items: PreviewItemView[],
  willRename: PreviewItemView[],
  summary?: PreviewSummary,
): string[] {
  const lines: string[] = [];
  // First, and phrased as a failure rather than an advisory: this is the one line describing files
  // the executor will not be able to move at all. An aggregate count, never a list of paths - a
  // selection reaches library size, and this text goes into a native confirm box that cannot scroll.
  const inFlightOverflow = summary?.inFlightPathOverflowCount ?? 0;
  if (inFlightOverflow > 0) {
    const them = inFlightOverflow === 1 ? "it" : "them";
    lines.push(
      `⚠ ${inFlightOverflow} cannot be copied across drives: the temporary copy's path would be too ` +
        `long. Shorten the destination folder or the filename template for ${them}.`,
    );
  }
  const skips = skipLine(tallySkips(items));
  if (skips !== null) lines.push(skips);
  const cleaned = willRename.filter((it) => it.sanitized).length;
  if (cleaned > 0) lines.push(`⚠ ${cleaned} had illegal characters cleaned up.`);
  const numbered = willRename.filter((it) => it.suffixed).length;
  if (numbered > 0) {
    lines.push(`⚠ ${numbered} got a number added to avoid a name clash (e.g. "name (1)").`);
  }
  return lines;
}

/**
 * The text for the window.confirm gate shown before a bulk rename runs, and the count of items that
 * will actually change. A zero count still returns text, and the handler cancels even on OK.
 */
export function buildConfirmSummary(
  items: PreviewItemView[],
  summary?: PreviewSummary,
): {
  text: string;
  willRenameCount: number;
} {
  const willRename = items.filter((it) => it.status === "rename" || it.status === "move");
  const n = willRename.length;
  const m = items.length;

  const warnings = warningLines(items, willRename, summary);

  const blastLines = buildBlastLines(summary);

  const warningBlock = warnings.length > 0 ? `${warnings.join("\n")}\n\n` : "";
  const blastBlock = blastLines.length > 0 ? `${blastLines.join("\n")}\n\n` : "";

  if (n === 0) {
    const selection = m === 1 ? "the selected item is" : `all ${m} selected items are`;
    const text =
      `Nothing will be renamed: ${selection} skipped or already named correctly.\n\n` +
      warningBlock +
      `Click OK to dismiss.`;
    return { text, willRenameCount: 0 };
  }

  const header =
    n === m ? `Rename ${n} selected item${plural(n)}?` : `Rename ${n} of ${m} selected items?`;

  const examples = willRename.slice(0, SAMPLE_LIMIT).map((it) => {
    const oldName = basename(it.oldFullPath);
    const newName = it.newBasename || basename(it.newFullPath);
    return `  ${oldName}  →  ${newName}`;
  });
  const remaining = n - examples.length;
  if (remaining > 0) examples.push(`  … and ${remaining} more.`);

  const level: ConfirmLevel = summary?.confirmLevel ?? "light";
  const callToAction = confirmCallToAction(level);

  const text =
    `${header}\n\n` +
    warningBlock +
    blastBlock +
    `Examples:\n${examples.join("\n")}\n\n` +
    callToAction;

  return { text, willRenameCount: n };
}
