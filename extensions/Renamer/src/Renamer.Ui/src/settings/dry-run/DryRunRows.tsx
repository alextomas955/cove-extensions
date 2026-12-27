/** No column sorts, because a sort needs every row and only a part of them is loaded. */
import { useEffect, useRef } from "react";
import { useVirtualizer } from "@tanstack/react-virtual";

import { Button, Spinner } from "@cove-extensions/ui-shared";
import { ErrorBox } from "./Dialog";
import { basename } from "../../common/lib/pathLogic";
import type { RenamerOptions } from "../options";
import type { ScanBucketKind, ScanRow } from "../../wire";
import { WarningBadges } from "./WarningBadge";
import { useScanRows } from "./useScanRows";
import { assetHref, rowsFooterText, shouldContinueWalk, type DryRunFilter } from "./dryRunLogic";

// Inline, because Cove's stylesheet has no class for these tracks.
const GRID_TEMPLATE = {
  gridTemplateColumns: "5rem minmax(0,1fr) minmax(0,1fr) minmax(0,1fr) auto",
} as const;
// In pixels: `py-2` and one line of text.
const ROW_HEIGHT = 37;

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

function DryRunRow({
  item,
  height,
  offset,
}: Readonly<{ item: ScanRow; height: number; offset: number }>) {
  const willChange = item.bucket === "willChange";
  const oldName = basename(item.oldFullPath);
  const newName = basename(item.newFullPath);
  const targetFolder = dirname(item.newFullPath);
  const oldFolder = dirname(item.oldFullPath);
  // A move to another folder can leave the name as it was.
  const nameChanged = willChange && newName !== oldName;
  const folderMoved = willChange && targetFolder !== oldFolder;
  const assetPath = assetHref(item.kind, item.entityId);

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
        {assetPath ? (
          <a
            href={window.location.origin + assetPath}
            target="_blank"
            rel="noopener noreferrer"
            aria-label={`Open ${oldName} in Cove (new tab)`}
            className="text-accent"
          >
            {oldName}
          </a>
        ) : (
          oldName
        )}
      </span>
      <span
        className={`truncate px-3 py-2 font-mono text-sm ${willChange ? "text-foreground" : "text-muted"}`}
        title={willChange ? item.newFullPath : undefined}
      >
        {newNameLabel(item.bucket, nameChanged, newName)}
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

export function DryRunRows({
  options,
  enabled,
  query,
  filter,
  bucketTotal,
}: Readonly<{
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

  const scrollRef = useRef<HTMLDivElement>(null);
  // eslint-disable-next-line react-hooks/incompatible-library -- TanStack Virtual returns functions the React Compiler cannot memoize; the virtualizer is used inline here, not passed to a memoized child.
  const rowVirtualizer = useVirtualizer({
    count: rows.length,
    getScrollElement: () => scrollRef.current,
    estimateSize: () => ROW_HEIGHT,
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
      <div className="overflow-hidden rounded border border-border text-sm">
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

        <div ref={scrollRef} className="h-96 overflow-y-auto">
          {rows.length === 0 ? (
            <p className="px-3 py-8 text-center text-sm text-secondary">
              {emptyText(loading, complete, searching)}
            </p>
          ) : (
            <div
              className="relative w-full"
              style={{ height: `${rowVirtualizer.getTotalSize()}px` }}
            >
              {virtualRows.map((vRow) => {
                const item = rows[vRow.index];
                return (
                  <DryRunRow
                    key={`${item.kind}-${item.fileId}`}
                    item={item}
                    height={vRow.size}
                    offset={vRow.start}
                  />
                );
              })}
            </div>
          )}
        </div>

        {/* Never asks the user to scroll: a few rows leave nothing to scroll. */}
        <div className="flex flex-wrap items-center justify-between gap-2 border-t border-border bg-card px-3 py-2 text-xs text-muted">
          <span>
            {rowsFooterText({
              loaded: rows.length,
              total: bucketTotal,
              searching,
              complete,
              examined,
            })}
          </span>
          {complete ? null : (
            <Button variant="ghost" onClick={loadMore} disabled={loading}>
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
