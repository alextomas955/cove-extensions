import { useLayoutEffect, useRef, type ReactNode } from "react";
import { AlertTriangle, CircleAlert, CornerDownRight, type LucideIcon } from "lucide-react";
import {
  Button,
  BUTTON_CLASS,
  GROUPED_BUTTON_CLASS,
  hueColor,
  useLightScheme,
  type StatusHue,
} from "@cove-extensions/ui-shared";

import { basename } from "../common/lib/basename";
import { Dialog } from "../common/ui/Dialog";
import type { PreviewItemView, PreviewSummary } from "../wire";
import { formatSize, skipSentence } from "./confirmSummary";

const TITLE_ID = "rename-selected-title";
const DESC_ID = "rename-selected-summary";

const SAMPLE_LIMIT = 5;

/**
 * With nothing to rename it asks nothing, and says why. Cove's `ConfirmDialog` takes one plain text, which
 * cannot set the names apart from the words around them.
 */
export function RenameQuestion({
  items,
  summary,
  onConfirm,
  onCancel,
}: Readonly<{
  items: PreviewItemView[];
  summary: PreviewSummary;
  onConfirm: () => void;
  onCancel: () => void;
}>) {
  const cancelRef = useRef<HTMLButtonElement>(null);
  // The dialog gives the focus to its first tab stop, which is the text. Enter must cancel here.
  useLayoutEffect(() => cancelRef.current?.focus(), []);

  const willRename = items.filter(({ status }) => status === "rename" || status === "move");
  const n = willRename.length;
  const m = items.length;

  return (
    <Dialog
      titleId={TITLE_ID}
      title={questionTitle(n, m)}
      describedById={DESC_ID}
      onCancel={onCancel}
      footer={
        <div className="flex justify-end gap-3">
          <button
            ref={cancelRef}
            type="button"
            onClick={onCancel}
            className={`inline-flex ${BUTTON_CLASS.ghost}`}
          >
            {n > 0 ? "Cancel" : "Close"}
          </button>
          {n > 0 ? (
            <Button className={GROUPED_BUTTON_CLASS} onClick={onConfirm}>
              Rename
            </Button>
          ) : null}
        </div>
      }
    >
      {/* A tab stop, because the arrow keys scroll the text only while the focus is inside it. */}
      <section
        id={DESC_ID}
        aria-labelledby={TITLE_ID}
        tabIndex={0} // NOSONAR
        className="space-y-4 text-sm"
        // Drawn inside the box, because the part that scrolls cuts off what is outside it.
        style={{ outlineOffset: "-2px" }}
      >
        {n === 0 ? <p className="text-secondary">{nothingSentence(items)}</p> : null}

        <BeforeTheFiles items={items} summary={summary} renames={n > 0} />
        {n > 0 ? <WhatChanges items={willRename} summary={summary} /> : null}
      </section>
    </Dialog>
  );
}

function nothingSentence(items: PreviewItemView[]): string {
  const m = items.length;
  // A file that Renamer leaves alone is one of them, so its name can be another than the template's.
  const unchanged = items.filter(({ status }) => status === "noOp").length;
  const skipped = m - unchanged;
  if (unchanged > 0 && skipped > 0) {
    const need = unchanged === 1 ? "needs" : "need";
    const rest = skipped === 1 ? "The other is skipped." : "The others are skipped.";
    return `${unchanged} of the ${m} selected items ${need} no change. ${rest}`;
  }
  const all = m === 2 ? "Both" : `All ${m}`;
  if (unchanged > 0) {
    return m === 1 ? "The selected item needs no change." : `${all} selected items need no change.`;
  }
  return m === 1 ? "The selected item is skipped." : `${all} selected items are skipped.`;
}

function questionTitle(n: number, m: number): string {
  if (n === 0) return "Nothing to rename";
  if (n < m) return `Rename ${n} of ${m} selected items?`;
  return `Rename ${n} selected ${n === 1 ? "item" : "items"}?`;
}

function BeforeTheFiles({
  items,
  summary,
  renames,
}: Readonly<{ items: PreviewItemView[]; summary: PreviewSummary; renames: boolean }>) {
  const overflow = summary.inFlightPathOverflowCount;
  const skips = skipSentence(items);
  return (
    <Lines>
      {overflow > 0 ? (
        <Line icon={CircleAlert} hue="red">
          {overflow} cannot be copied across drives: the temporary copy&apos;s path would be too
          long. Shorten the destination folder or the filename template for{" "}
          {overflow === 1 ? "it" : "them"}.
        </Line>
      ) : null}
      {renames
        ? summary.volumePairs.map(({ from, to, count, bytes }) => (
            <Line key={`${from} ${to}`} icon={CornerDownRight}>
              {count} {count === 1 ? "item" : "items"} ({formatSize(bytes)}){" "}
              {count === 1 ? "moves" : "move"} from <Mono>{from}</Mono> to <Mono>{to}</Mono>.
            </Line>
          ))
        : null}
      {skips === null ? null : (
        <Line icon={AlertTriangle} hue="amber">
          {skips}
        </Line>
      )}
    </Lines>
  );
}

function WhatChanges({
  items,
  summary,
}: Readonly<{ items: PreviewItemView[]; summary: PreviewSummary }>) {
  const cleaned = items.filter((it) => it.sanitized).length;
  const numbered = items.filter((it) => it.suffixed).length;
  return (
    <>
      <Files items={items} />
      <Lines>
        {cleaned > 0 ? (
          <Line icon={AlertTriangle} hue="amber">
            Some characters are removed or replaced in {cleaned} {cleaned === 1 ? "name" : "names"}.
          </Line>
        ) : null}
        {numbered > 0 ? (
          <Line icon={AlertTriangle} hue="amber">
            {numbered} {numbered === 1 ? "file gets" : "files get"} a number, such as{" "}
            <Mono>&quot;name (1)&quot;</Mono>, because{" "}
            {numbered === 1 ? "its name is" : "their names are"} taken.
          </Line>
        ) : null}
      </Lines>
      <p className="text-secondary">
        {summary.confirmLevel === "heavy"
          ? "Files that move to another drive are copied, so this can take a long time. "
          : null}
        You can undo this for 7 days.
      </p>
    </>
  );
}

/** Takes no space when none of its lines applies. */
function Lines({ children }: Readonly<{ children: ReactNode }>) {
  return <div className="space-y-2 empty:hidden">{children}</div>;
}

function Line({
  icon: Icon,
  hue,
  children,
}: Readonly<{ icon: LucideIcon; hue?: StatusHue; children: ReactNode }>) {
  const light = useLightScheme();
  return (
    <div
      className={`flex items-start gap-2 ${hue ? "" : "text-foreground"}`}
      style={hue ? { color: hueColor(hue, light) } : undefined}
    >
      <Icon
        className={`mt-0.5 h-4 w-4 shrink-0 ${hue ? "" : "text-secondary"}`}
        aria-hidden="true"
      />
      <p className="min-w-0">{children}</p>
    </div>
  );
}

function Mono({ children }: Readonly<{ children: ReactNode }>) {
  return <span className="break-words font-mono text-foreground">{children}</span>;
}

function Files({ items }: Readonly<{ items: PreviewItemView[] }>) {
  const shown = items.slice(0, SAMPLE_LIMIT);
  const remaining = items.length - shown.length;
  return (
    <div>
      <h3 className="mb-1 text-xs font-medium uppercase tracking-wide text-secondary">Files</h3>
      <ul className="overflow-hidden rounded border border-border">
        {shown.map((it) => (
          <li
            key={it.fileId}
            className="break-words border-b border-border px-3 py-2 font-mono text-xs leading-5 last:border-b-0 sm:text-sm"
          >
            <p className="text-secondary line-through">
              <span className="sr-only">Current name: </span>
              {basename(it.oldFullPath)}
            </p>
            <p className="font-semibold text-foreground">
              <span className="sr-only">New name: </span>→{" "}
              {it.newBasename || basename(it.newFullPath)}
            </p>
          </li>
        ))}
        {remaining > 0 ? (
          <li className="bg-card px-3 py-2 text-xs text-secondary">… and {remaining} more.</li>
        ) : null}
      </ul>
    </div>
  );
}
