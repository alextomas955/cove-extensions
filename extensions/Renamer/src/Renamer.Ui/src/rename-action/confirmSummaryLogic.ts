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
  // One decimal below 10, so that a 1.5 GB move does not read as 2 GB.
  if (unit === 0) return `${Math.round(value)} ${SIZE_UNITS[unit]}`;
  return value >= 10
    ? `${Math.round(value)} ${SIZE_UNITS[unit]}`
    : `${value.toFixed(1)} ${SIZE_UNITS[unit]}`;
}

function buildBlastLines(summary?: PreviewSummary): string[] {
  return (summary?.volumePairs ?? []).map(
    (p) =>
      `↪ ${p.count} item${plural(p.count)} (${formatSize(p.bytes)}) move${p.count === 1 ? "s" : ""} from ${p.from} to ${p.to}.`,
  );
}

function closingLine(level: ConfirmLevel): string {
  const reversibility = "You can undo this afterwards.";
  switch (level) {
    case "heavy":
      return (
        "This is a large move to another drive. The files are copied, which can take a while. " +
        reversibility
      );
    case "standard":
      return `This moves files to another drive. ${reversibility}`;
    default:
      return reversibility;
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
  // First, because these files cannot be moved at all.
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

/** With a count of zero there is nothing to confirm, and the text says why. */
export function buildConfirmSummary(
  items: PreviewItemView[],
  summary?: PreviewSummary,
): {
  title: string;
  message: string;
  willRenameCount: number;
} {
  const willRename = items.filter((it) => it.status === "rename" || it.status === "move");
  const n = willRename.length;
  const m = items.length;

  const warnings = warningLines(items, willRename, summary).join("\n");

  if (n === 0) {
    const selection = m === 1 ? "The selected item is" : `All ${m} selected items are`;
    return {
      title: "Nothing to rename",
      message: paragraphs(`${selection} skipped or already named correctly.`, warnings),
      willRenameCount: 0,
    };
  }

  // Cove's dialog is narrow and collapses spaces, so each new name starts its own line.
  const examples = willRename.slice(0, SAMPLE_LIMIT).map((it) => {
    const oldName = basename(it.oldFullPath);
    const newName = it.newBasename || basename(it.newFullPath);
    return `${oldName}\n→ ${newName}`;
  });
  const remaining = n - examples.length;
  if (remaining > 0) examples.push(`… and ${remaining} more.`);

  return {
    title:
      n === m ? `Rename ${n} selected item${plural(n)}?` : `Rename ${n} of ${m} selected items?`,
    message: paragraphs(
      warnings,
      buildBlastLines(summary).join("\n"),
      `Examples:\n${examples.join("\n")}`,
      closingLine(summary?.confirmLevel ?? "light"),
    ),
    willRenameCount: n,
  };
}

function paragraphs(...blocks: string[]): string {
  return blocks.filter((block) => block !== "").join("\n\n");
}
