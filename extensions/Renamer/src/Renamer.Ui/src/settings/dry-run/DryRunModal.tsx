import { useEffect, useState } from "react";
import { Search } from "lucide-react";

import { Dialog, ErrorBox } from "./Dialog";
import { Button, ProgressBar, Spinner } from "@cove-extensions/ui-shared";
import type { RenamerOptions } from "../options";
import type { RenameProgress } from "../useRenameLibrary";
import { DryRunRows } from "./DryRunRows";
import { ScanProgress } from "./ScanProgress";
import { useLibraryScan, type ScanDisplay } from "./useLibraryScan";
import type { ScanSummaryView } from "../../wire";
import { formatEta, progressPercent, type DryRunFilter } from "./dryRunLogic";

const TITLE_ID = "rename-dry-run-title";
const DESC_ID = "rename-dry-run-summary";

// Each change starts a new walk from the beginning of the library.
const SEARCH_DEBOUNCE_MS = 350;

const SEGMENTS = [
  { filter: null, label: "All" },
  { filter: "willChange", label: "Will change" },
  { filter: "attention", label: "Needs attention" },
  { filter: "noChange", label: "No change" },
] as const;

export function DryRunModal({
  options,
  dirty,
  onClose,
  onRenameAll,
  renaming,
  renameProgress,
}: Readonly<{
  /** Saved or not, so that the scan previews unsaved edits. */
  options: RenamerOptions;
  /** The rename uses the saved options, so a dry run of unsaved ones previews another operation. */
  dirty: boolean;
  onClose: () => void;
  onRenameAll: () => void;
  /** True for a rename started here or on the page. */
  renaming: boolean;
  /** Null before the first sample. */
  renameProgress?: RenameProgress | null;
}>) {
  const [filter, setFilter] = useState<DryRunFilter>(null);
  const [search, setSearch] = useState("");
  const [query, setQuery] = useState("");
  // Kept from when the dialog opened, so that the rows and the summary describe one scan.
  const [scanOptions] = useState(options);
  // The page behind the dialog stays live. Discard, for one, clears `dirty` and leaves these rows
  // as they were.
  const scanIsStale = JSON.stringify(scanOptions) !== JSON.stringify(options);

  const scan = useLibraryScan(scanOptions);

  useEffect(() => {
    const timer = setTimeout(() => {
      setQuery(search);
    }, SEARCH_DEBOUNCE_MS);
    return () => {
      clearTimeout(timer);
    };
  }, [search]);

  // From the scan's summary, so a count does not move with the filter or as rows load.
  const counts = scan.summary;

  return (
    <Dialog titleId={TITLE_ID} describedById={DESC_ID} pending={renaming} onCancel={onClose}>
      <h2 id={TITLE_ID} className="mb-2 text-lg font-semibold text-foreground">
        Dry run
      </h2>

      {scan.error !== null && (
        <div className="mb-4">
          <ErrorBox>Couldn&apos;t scan your library: {scan.error}. Close and try again.</ErrorBox>
        </div>
      )}

      {scan.error === null && counts === null && <Scanning display={scan.progress} />}

      {scan.error === null && counts !== null && (
        <>
          {counts.totalFiles === 0 ? (
            <p id={DESC_ID} className="py-8 text-center text-sm text-secondary">
              No items match your current settings. Nothing to rename.
            </p>
          ) : (
            <>
              <div id={DESC_ID} className="mb-4 flex flex-wrap gap-2">
                {SEGMENTS.map((seg) => {
                  const n = rowsUnder(counts, seg.filter);
                  const active = filter === seg.filter;
                  if (n === 0 && seg.filter !== null) return null;
                  return (
                    <button
                      key={seg.label}
                      type="button"
                      onClick={() => {
                        setFilter(seg.filter);
                      }}
                      aria-pressed={active}
                      className={`rounded-lg border px-3 py-1 text-xs font-medium ${
                        active
                          ? "border-accent bg-accent/15 text-foreground"
                          : "border-border bg-card text-secondary hover:text-foreground"
                      }`}
                    >
                      {seg.label} ({n})
                    </button>
                  );
                })}
              </div>

              <div className="mb-3 flex items-center gap-2 rounded-lg border border-border bg-card px-3 py-1.5">
                <Search className="h-4 w-4 shrink-0 text-muted" aria-hidden />
                <input
                  type="text"
                  value={search}
                  onChange={(e) => {
                    setSearch(e.target.value);
                  }}
                  placeholder={filterPlaceholder(rowsUnder(counts, filter))}
                  aria-label="Filter the dry-run rows"
                  className="w-full bg-transparent text-sm text-foreground outline-none placeholder:text-muted"
                />
                {search ? (
                  <button
                    type="button"
                    onClick={() => {
                      setSearch("");
                    }}
                    className="shrink-0 text-xs text-muted hover:text-foreground"
                  >
                    Clear
                  </button>
                ) : null}
              </div>

              <DryRunRows
                options={scanOptions}
                enabled={scan.summary !== null}
                query={query}
                filter={filter}
                bucketTotal={rowsUnder(counts, filter)}
              />
            </>
          )}
        </>
      )}

      {renaming && renameProgress ? (
        <div className="mt-6 flex flex-col gap-2 text-sm text-secondary">
          <ProgressBar percent={progressPercent(renameProgress.progress)} label="Rename progress" />
          <div className="flex items-center justify-between gap-3">
            <span>
              Renaming… {renameProgress.subTask ?? `${progressPercent(renameProgress.progress)}%`}
            </span>
            <RenameEta etaSeconds={renameProgress.etaSeconds} />
          </div>
        </div>
      ) : null}

      {/* The rename uses the saved settings. Started from rows that show other settings, it would
          rename files that nobody previewed. */}
      {dirty || scanIsStale ? (
        <p className="mt-6 text-sm text-amber-400">
          {dirty
            ? "Previewing unsaved settings. Renaming uses the saved ones."
            : "Your settings changed after these rows were scanned. Run the dry run again."}
        </p>
      ) : null}

      <div className="mt-6 flex justify-end gap-3">
        <Button variant="ghost" onClick={onClose} disabled={renaming}>
          Close
        </Button>
        <Button
          onClick={onRenameAll}
          disabled={dirty || scanIsStale || renaming || !counts || counts.willChange === 0}
        >
          {renaming ? <Spinner /> : null}
          Rename {counts?.willChange ?? 0} {counts?.willChange === 1 ? "file" : "files"}
        </Button>
      </div>
    </Dialog>
  );
}

function rowsUnder(counts: ScanSummaryView, filter: DryRunFilter): number {
  return filter === null ? counts.totalFiles : counts[filter];
}

function filterPlaceholder(rows: number): string {
  return `Filter ${rows} row${rows === 1 ? "" : "s"}`;
}

function Scanning({ display }: Readonly<{ display: ScanDisplay | null }>) {
  if (display) return <ScanProgress display={display} />;
  return (
    <div className="flex items-center gap-2 py-8 text-sm text-secondary">
      <Spinner />
      Scanning your library…
    </div>
  );
}

function RenameEta({ etaSeconds }: Readonly<{ etaSeconds?: number | null }>) {
  const eta = formatEta(etaSeconds);
  return eta ? <span className="text-muted">{eta}</span> : null;
}
