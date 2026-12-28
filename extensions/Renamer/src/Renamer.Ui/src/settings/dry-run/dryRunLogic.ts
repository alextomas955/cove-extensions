import type { RenamerFileKind, ScanBucketKind } from "../../wire";

/** Null is every row. */
export type DryRunFilter = ScanBucketKind | null;

interface WalkProgress {
  readonly loadedRows: number;
  readonly targetRows: number;
  readonly hasMore: boolean;
  readonly loading: boolean;
  readonly hasError: boolean;
}

/**
 * Reads the cursor and not the last page's row count: the server limits how many entities it
 * examines per request, so an empty page with a cursor is normal. A failed page stops the walk, or
 * it would be requested again without end.
 */
export function shouldContinueWalk(progress: WalkProgress): boolean {
  return (
    progress.hasMore &&
    !progress.loading &&
    !progress.hasError &&
    progress.loadedRows < progress.targetRows
  );
}

const IN_FLIGHT_OVERFLOW_LABEL = "Too long to copy across drives";

export function inFlightOverflowLabel(item: { inFlightPathOverflow?: boolean }): string | null {
  return item.inFlightPathOverflow === true ? IN_FLIGHT_OVERFLOW_LABEL : null;
}

interface RowsFooter {
  readonly loaded: number;
  readonly total: number;
  readonly searching: boolean;
  readonly complete: boolean;
  /** Includes the pages that matched nothing. */
  readonly examined: number;
}

/**
 * A finished walk states the rows it loaded, because a library that changed since the scan can give
 * more rows than the scan counted.
 */
export function rowsFooterText(footer: RowsFooter): string {
  const { loaded, total, searching, complete, examined } = footer;
  if (complete) {
    const noun = loaded === 1 ? "row" : "rows";
    return `All ${loaded} ${searching ? "matching " : ""}${noun}, in scan order`;
  }
  // A search has no known total until the walk ends, and a library that grew can load more rows
  // than the total.
  const denominatorKnown = !searching && loaded <= total;
  const lastFigure = denominatorKnown ? total : loaded;
  const noun = lastFigure === 1 ? "row" : "rows";
  const qualifier = searching ? "matching " : "";
  const counted = denominatorKnown
    ? `${loaded} of ${total} ${noun} loaded`
    : `${loaded} ${qualifier}${noun} loaded`;
  return `${counted}, in scan order (by type, then by item). Checked ${examined} items so far…`;
}

/** Cove's detail-page path for each kind. */
const KIND_SEGMENT: Record<RenamerFileKind, string> = {
  video: "video",
  image: "image",
  audio: "audio",
  text: "text",
};

export function assetHref(kind: RenamerFileKind, entityId: number | undefined): string | null {
  if (typeof entityId !== "number" || entityId <= 0) return null;
  return `/${KIND_SEGMENT[kind]}/${entityId}`;
}

function clampProgress(raw: number | undefined | null): number {
  if (raw === undefined || raw === null || Number.isNaN(raw)) return 0;
  if (raw < 0) return 0;
  if (raw > 1) return 1;
  return raw;
}

export function progressPercent(raw: number | undefined | null): number {
  return Math.round(clampProgress(raw) * 100);
}

/** The scan holds its progress at 0.99 until its result is stored. */
export function isFinalizing(raw: number | undefined | null): boolean {
  const p = clampProgress(raw);
  return p >= 0.99 && p < 1;
}

export function formatEta(seconds: number | undefined | null): string | null {
  if (seconds === undefined || seconds === null || Number.isNaN(seconds) || seconds < 0)
    return null;
  if (seconds < 60) return `~${Math.round(seconds)}s left`;
  if (seconds < 3600) return `~${Math.max(1, Math.round(seconds / 60))}m left`;
  return `~${Math.max(1, Math.round(seconds / 3600))}h left`;
}

/**
 * A new query or bucket is a new walk. The query is normalized as the server does it, so a stray
 * space or a change of case keeps the loaded rows.
 */
export function walkKey(query: string, bucket: DryRunFilter): string {
  return `${bucket ?? "all"} ${query.trim().toLowerCase()}`;
}
