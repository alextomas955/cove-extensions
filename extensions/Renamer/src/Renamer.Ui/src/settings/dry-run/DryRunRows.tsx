/** No column sorts, because a sort needs every row and only a part of them is loaded. */
import { useCallback, useEffect, useRef, useState, type RefObject } from "react";
import { useVirtualizer } from "@tanstack/react-virtual";

import { Button, GROUPED_BUTTON_CLASS, Spinner } from "@cove-extensions/ui-shared";
import { ErrorBox } from "./Dialog";
import { basename } from "../../common/lib/basename";
import { useStackedLayout } from "../../common/lib/useStackedLayout";
import type { RenamerOptions } from "../options";
import type { ScanBucketKind, ScanRow } from "../../wire";
import { WarningBadges } from "./WarningBadge";
import { useScanRows } from "./useScanRows";
import { assetHref, rowsFooterText, shouldContinueWalk, type DryRunFilter } from "./libraryScan";

// Inline, because Cove's stylesheet has no class for these tracks.
const GRID_TEMPLATE = {
  gridTemplateColumns: "5rem minmax(0,1fr) minmax(0,1fr) minmax(0,1fr) auto",
} as const;
// In pixels: `py-2` and one line of text.
const ROW_HEIGHT = 37;
// A first guess. Each stacked row is measured, because a long name takes more lines.
const STACKED_ROW_HEIGHT = 96;

// Rows kept past the last visible one, so that a scroll does not wait for a request.
const PREFETCH_ROWS = 12;

const COLUMNS = ["Type", "Current name", "New name", "destination"] as const;

function dirname(p: string): string {
  const i = Math.max(p.lastIndexOf("/"), p.lastIndexOf("\\"));
  return i < 0 ? "" : p.slice(0, i);
}

// The badge of such a row says why it needs attention.
function newNameLabel(bucket: ScanBucketKind, nameChanged: boolean, newName: string): string {
  if (bucket === "noChange") return "(unchanged)";
  if (bucket !== "willChange") return "";
  return nameChanged ? newName : "(name unchanged)";
}

function emptyText(loading: boolean, complete: boolean, searching: boolean): string {
  if (loading) return "Looking…";
  if (complete) {
    return searching ? "Nothing in your library matches that search." : "No rows in this view.";
  }
  return searching
    ? "No matches yet. There is more of your library left to search."
    : "No rows yet. There is more of your library left to read.";
}

function readRow(item: ScanRow) {
  const willChange = item.bucket === "willChange";
  const oldName = basename(item.oldFullPath);
  const newName = basename(item.newFullPath);
  const targetFolder = dirname(item.newFullPath);
  const oldFolder = dirname(item.oldFullPath);
  // A move to another folder can leave the name as it was.
  const nameChanged = willChange && newName !== oldName;
  const folderMoved = willChange && targetFolder !== oldFolder;
  return {
    oldName,
    newName: newNameLabel(item.bucket, nameChanged, newName),
    targetFolder,
    willChange,
    nameChanged,
    folderMoved,
  };
}

function OldName({
  item,
  name,
  className = "",
}: Readonly<{ item: ScanRow; name: string; className?: string }>) {
  const assetPath = assetHref(item.kind, item.entityId);
  if (!assetPath) return <span className={className}>{name}</span>;
  return (
    <a
      href={window.location.origin + assetPath}
      target="_blank"
      rel="noopener noreferrer"
      aria-label={`Open ${name} in Cove (new tab)`}
      className={`text-accent ${className}`}
    >
      {name}
    </a>
  );
}

function TableRow({
  item,
  height,
  offset,
}: Readonly<{ item: ScanRow; height: number; offset: number }>) {
  const { oldName, newName, targetFolder, willChange, folderMoved } = readRow(item);

  return (
    <div
      className={`absolute left-0 grid w-full items-center border-b border-border hover:bg-card ${willChange ? "" : "opacity-70"}`}
      style={{
        ...GRID_TEMPLATE,
        height: `${height}px`,
        transform: `translateY(${offset}px)`,
      }}
    >
      <span className="px-3 py-2 text-sm text-secondary">{item.kind}</span>
      <span className="truncate px-3 py-2 font-mono text-sm text-muted" title={item.oldFullPath}>
        <OldName item={item} name={oldName} />
      </span>
      <span
        className={`truncate px-3 py-2 font-mono text-sm ${willChange ? "text-foreground" : "text-muted"}`}
        title={willChange ? item.newFullPath : undefined}
      >
        {newName}
      </span>
      <span className="truncate px-3 py-2 font-mono text-xs text-muted" title={targetFolder}>
        {folderMoved ? <span className="text-foreground">→ {targetFolder}</span> : targetFolder}
      </span>
      <span className="px-3 py-2">
        <WarningBadges item={item} />
      </span>
    </div>
  );
}

/** Names and folders wrap, because a touch screen shows no tooltip for a cut one. */
function StackedRow({
  item,
  index,
  offset,
  measure,
}: Readonly<{
  item: ScanRow;
  index: number;
  offset: number;
  measure: (row: HTMLElement | null) => void;
}>) {
  const { oldName, newName, targetFolder, nameChanged, folderMoved } = readRow(item);

  return (
    <div
      ref={measure}
      // The virtualizer reads the row's index from here.
      data-index={index}
      className="absolute left-0 w-full border-b border-border px-3 pb-3"
      style={{ transform: `translateY(${offset}px)` }}
    >
      <div className="flex items-start justify-between gap-3">
        <span className="min-w-0 break-all font-mono text-xs leading-5 text-secondary">
          <OldName item={item} name={oldName} className="flex min-h-11 items-center" />
        </span>
        <span className="shrink-0 py-3 text-xs leading-5 text-secondary">{item.kind}</span>
      </div>
      {newName ? (
        <p
          className={`break-all font-mono text-xs leading-5 ${nameChanged ? "text-foreground" : "text-secondary"}`}
        >
          <span className="sr-only">New name: </span>
          {newName}
        </p>
      ) : null}
      {targetFolder ? (
        <p
          className={`break-all font-mono text-xs leading-5 ${folderMoved ? "text-foreground" : "text-secondary"}`}
        >
          <span className="sr-only">Destination: </span>
          {folderMoved ? "→ " : null}
          {targetFolder}
        </p>
      ) : null}
      <div className="pt-1">
        <WarningBadges item={item} />
      </div>
    </div>
  );
}

function ColumnNames({ stacked }: Readonly<{ stacked: boolean }>) {
  if (stacked) {
    return (
      <div className="border-b border-border bg-card px-3 py-2 text-xs font-medium uppercase tracking-wide text-secondary">
        <div className="flex justify-between gap-3">
          <span>Current name</span>
          <span>Type</span>
        </div>
        <div className="flex flex-wrap gap-x-3">
          <span>New name</span>
          <span>Destination</span>
        </div>
      </div>
    );
  }
  return (
    <div className="grid items-center border-b border-border bg-card" style={GRID_TEMPLATE}>
      {COLUMNS.map((label) => (
        <span
          key={label}
          className="px-3 py-2 text-xs font-medium uppercase tracking-wide text-muted"
        >
          {label}
        </span>
      ))}
      <span className="px-3 py-2" />
    </div>
  );
}

export function DryRunRows({
  dialogBodyRef,
  options,
  enabled,
  query,
  filter,
  bucketTotal,
}: Readonly<{
  /** Scrolls the rows when they are stacked. */
  dialogBodyRef: RefObject<HTMLDivElement | null>;
  /** The options the scan ran with. */
  options: RenamerOptions;
  /** False until the summary has loaded. */
  enabled: boolean;
  query: string;
  filter: DryRunFilter;
  bucketTotal: number;
}>) {
  const { rows, loadMore, loading, complete, examined, pagesLoaded, error } = useScanRows(
    options,
    enabled,
    query,
    filter,
  );

  const stacked = useStackedLayout();
  const tableBodyRef = useRef<HTMLDivElement>(null);
  // How far the rows begin below the top of the element that scrolls them.
  const [rowsTop, setRowsTop] = useState(0);
  const placeRows = useCallback((list: HTMLDivElement | null) => {
    if (list) setRowsTop(list.offsetTop);
  }, []);
  const getItemKey = useCallback(
    (index: number) => `${stacked ? "stacked" : "table"}-${index}`,
    [stacked],
  );
  // eslint-disable-next-line react-hooks/incompatible-library -- TanStack Virtual returns functions the React Compiler cannot memoize; the virtualizer is used inline here, not passed to a memoized child.
  const rowVirtualizer = useVirtualizer({
    count: rows.length,
    getScrollElement: () => (stacked ? dialogBodyRef : tableBodyRef).current,
    estimateSize: () => (stacked ? STACKED_ROW_HEIGHT : ROW_HEIGHT),
    // Its own key per layout, so that a turned phone does not keep the heights of the other one.
    getItemKey,
    scrollMargin: rowsTop,
    overscan: PREFETCH_ROWS,
  });

  const virtualRows = rowVirtualizer.getVirtualItems();
  const lastVisible = virtualRows.at(-1)?.index ?? -1;
  const targetRows = lastVisible + PREFETCH_ROWS + 1;
  // `pagesLoaded` is a dependency because a page can carry no rows. Nothing else changes then, and
  // the next page still has to be requested.
  useEffect(() => {
    if (
      shouldContinueWalk({
        loadedRows: rows.length,
        targetRows,
        hasMore: !complete,
        loading,
        hasError: error !== null,
      })
    )
      loadMore();
  }, [rows.length, targetRows, complete, loading, pagesLoaded, error, loadMore]);

  const searching = query.trim() !== "";

  return (
    <>
      <div className="flex min-h-0 flex-col overflow-hidden rounded border border-border text-sm">
        <ColumnNames stacked={stacked} />

        <div ref={tableBodyRef} className={stacked ? "" : "relative h-96 min-h-0 overflow-y-auto"}>
          {rows.length === 0 ? (
            <p className="px-3 py-8 text-center text-sm text-secondary">
              {emptyText(loading, complete, searching)}
            </p>
          ) : (
            <div
              key={stacked ? "stacked" : "table"}
              ref={placeRows}
              className="relative w-full"
              style={{ height: `${rowVirtualizer.getTotalSize()}px` }}
            >
              {virtualRows.map((vRow) => {
                const item = rows[vRow.index];
                const offset = vRow.start - rowsTop;
                return stacked ? (
                  <StackedRow
                    key={vRow.key}
                    item={item}
                    index={vRow.index}
                    offset={offset}
                    measure={rowVirtualizer.measureElement}
                  />
                ) : (
                  <TableRow key={vRow.key} item={item} height={vRow.size} offset={offset} />
                );
              })}
            </div>
          )}
        </div>

        {/* Never asks the user to scroll: a few rows leave nothing to scroll. */}
        <div className="flex flex-wrap items-center justify-between gap-2 border-t border-border bg-card px-3 py-2 text-xs text-muted">
          <span className="min-w-full flex-1 sm:min-w-0">
            {rowsFooterText({
              loaded: rows.length,
              total: bucketTotal,
              searching,
              complete,
              examined,
            })}
          </span>
          {complete ? null : (
            <Button
              variant="ghost"
              className={GROUPED_BUTTON_CLASS}
              onClick={loadMore}
              disabled={loading}
            >
              {loading ? <Spinner /> : null}
              {searching ? "Keep searching" : "Load more"}
            </Button>
          )}
        </div>
      </div>

      {error ? (
        <div className="mt-3">
          <ErrorBox>
            Couldn&apos;t load more rows: {error}. The rows above are still accurate; try again.
          </ErrorBox>
        </div>
      ) : null}
    </>
  );
}
