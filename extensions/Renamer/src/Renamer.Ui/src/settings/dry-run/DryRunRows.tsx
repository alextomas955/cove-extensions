/** No column sorts, because a sort needs every row and only a part of them is loaded. */
import { useCallback, useEffect, useRef, useState, type RefObject } from "react";
import { useVirtualizer } from "@tanstack/react-virtual";

import { Button, GROUPED_BUTTON_CLASS, Spinner } from "@cove-extensions/ui-shared";
import { ErrorBox } from "../../common/ui/Dialog";
import { basename } from "../../common/lib/basename";
import { useStackedLayout } from "../../common/lib/useStackedLayout";
import type { RenamerOptions } from "../options";
import type { ScanBucketKind, ScanRow } from "../../wire";
import { WarningBadges, WarningBadgesOnOneLine } from "./WarningBadge";
import { badgesFor } from "./rowBadges";
import { useScanRows } from "./useScanRows";
import { assetHref, rowsFooterText, shouldContinueWalk, type DryRunFilter } from "./libraryScan";

// Inline, because Cove's stylesheet has no class for these tracks. Each row is a grid of its own, so a
// track that takes the width of its content would start the columns at another place in every row.
const GRID_TEMPLATE = {
  gridTemplateColumns: "minmax(0,1fr) minmax(0,1.5fr) minmax(0,1fr) 5rem",
} as const;
// Of the New name and Destination columns together.
const NEW_NAME_SHARE = "60%";
// In pixels: `py-2` and one line of text.
const ROW_HEIGHT = 37;
// A first guess. Each stacked row is measured, because a long name takes more lines.
const STACKED_ROW_HEIGHT = 96;

// Rows kept past the last visible one, so that a scroll does not wait for a request.
const PREFETCH_ROWS = 12;

const COLUMNS = ["Current name", "New name", "Destination", "Type"] as const;

function dirname(p: string): string {
  const i = Math.max(p.lastIndexOf("/"), p.lastIndexOf("\\"));
  return i < 0 ? "" : p.slice(0, i);
}

// The badge of a row that does not change says why.
function newNameLabel(bucket: ScanBucketKind, nameChanged: boolean, newName: string): string {
  if (bucket !== "willChange") return "";
  return nameChanged ? newName : "(name unchanged)";
}

function emptyText(loading: boolean, complete: boolean, searching: boolean): string {
  if (loading) return "Looking…";
  if (complete) {
    return searching ? "No rows in this view match that search." : "No rows in this view.";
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
  // Inside a flex row, only an item with no minimum width lets a long name wrap.
  const text = <span className="min-w-0">{name}</span>;
  if (!assetPath) return <span className={className}>{text}</span>;
  return (
    <a
      href={window.location.origin + assetPath}
      target="_blank"
      rel="noopener noreferrer"
      aria-label={`Open ${name} in Cove (new tab)`}
      className={`text-accent ${className}`}
    >
      {text}
    </a>
  );
}

function TableRow({
  item,
  height,
  offset,
}: Readonly<{ item: ScanRow; height: number; offset: number }>) {
  const { oldName, newName, targetFolder, willChange, nameChanged, folderMoved } = readRow(item);
  const folder = (
    <span
      className="min-w-0 flex-1 truncate px-3 py-2 font-mono text-xs text-secondary"
      title={targetFolder}
    >
      {folderMoved ? <span className="text-foreground">→ {targetFolder}</span> : targetFolder}
    </span>
  );

  return (
    <div
      className="absolute left-0 grid w-full items-center border-b border-border hover:bg-card"
      style={{
        ...GRID_TEMPLATE,
        height: `${height}px`,
        transform: `translateY(${offset}px)`,
      }}
    >
      <span
        className="truncate px-3 py-2 font-mono text-sm text-secondary"
        title={item.oldFullPath}
      >
        <OldName item={item} name={oldName} />
      </span>
      {willChange ? (
        <span
          className={`truncate px-3 py-2 font-mono text-sm text-foreground ${nameChanged ? "font-semibold" : ""}`}
          title={item.newFullPath}
        >
          {newName}
        </span>
      ) : (
        // One cell for the badge and the folder, so that a long badge takes its room from the folder.
        // The badge has at least the width of the New name column, which keeps the folders in line.
        <span className="col-span-2 flex min-w-0 items-center">
          <span className="flex shrink-0 px-3" style={{ minWidth: NEW_NAME_SHARE }}>
            <WarningBadgesOnOneLine item={item} />
          </span>
          {folder}
        </span>
      )}
      {willChange && badgesFor(item).length > 0 ? (
        <span className="col-span-2 flex min-w-0 items-center pr-3">
          {folder}
          <WarningBadgesOnOneLine item={item} />
          <span className="sr-only">{item.kind}</span>
        </span>
      ) : (
        <>
          {willChange ? folder : null}
          <span className="px-3 py-2 text-sm text-secondary">{item.kind}</span>
        </>
      )}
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
      <div className="break-words font-mono text-xs leading-5 text-secondary">
        <OldName item={item} name={oldName} className="flex min-h-11 items-center" />
      </div>
      {newName ? (
        <p
          className={`break-words font-mono text-xs leading-5 ${nameChanged ? "font-semibold text-foreground" : "text-secondary"}`}
        >
          <span className="sr-only">New name: </span>
          {newName}
        </p>
      ) : null}
      <div className="flex items-start justify-between gap-3 text-xs leading-5">
        <p
          className={`min-w-0 break-words font-mono ${folderMoved ? "text-foreground" : "text-secondary"}`}
        >
          <span className="sr-only">Destination: </span>
          {folderMoved ? "→ " : null}
          {targetFolder}
        </p>
        <p className="shrink-0 text-secondary">
          <span className="sr-only">Type: </span>
          {item.kind}
        </p>
      </div>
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
        <div className="flex flex-wrap gap-x-3">
          <span>Current name</span>
          <span>New name</span>
        </div>
        <div className="flex justify-between gap-3">
          <span>Destination</span>
          <span>Type</span>
        </div>
      </div>
    );
  }
  return (
    <div
      className="sticky top-0 z-10 grid items-center border-b border-border bg-card"
      style={GRID_TEMPLATE}
    >
      {COLUMNS.map((label) => (
        <span
          key={label}
          className="px-3 py-2 text-xs font-medium uppercase tracking-wide text-secondary"
        >
          {label}
        </span>
      ))}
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
        {/* The names scroll with the rows, so that a scrollbar takes the same width from both. */}
        <div
          ref={tableBodyRef}
          className={stacked ? "" : "relative h-96 min-h-0 overflow-y-auto"}
          // So that a row which gets the keyboard focus does not stay under the names.
          style={stacked ? undefined : { scrollPaddingTop: `${rowsTop}px` }}
        >
          <ColumnNames stacked={stacked} />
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
        <div className="flex flex-wrap items-center justify-between gap-2 border-t border-border bg-card px-3 py-2 text-xs text-secondary">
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
