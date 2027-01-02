import { useEffect, useRef, useState } from "react";
import { Search } from "lucide-react";

import { Dialog, ErrorBox } from "../../common/ui/Dialog";
import {
  Button,
  GROUPED_BUTTON_CLASS,
  ProgressBar,
  Spinner,
  StatusText,
} from "@cove-extensions/ui-shared";
import type { RenamerOptions } from "../options";
import type { RenameProgress } from "../useRenameLibrary";
import { DryRunRows } from "./DryRunRows";
import { ScanProgress } from "./ScanProgress";
import { useLibraryScan, type ScanDisplay } from "./useLibraryScan";
import type { ScanSummaryView } from "../../wire";
import { formatEta, progressPercent, type DryRunFilter } from "./libraryScan";

const TITLE_ID = "rename-dry-run-title";
const DESC_ID = "rename-dry-run-summary";

// Each change starts a new walk from the beginning of the library.
const SEARCH_DEBOUNCE_MS = 350;

const SEGMENTS = [
  { filter: "willChange", label: "Will change" },
  { filter: "attention", label: "Needs attention" },
  { filter: "noChange", label: "No change" },
  { filter: null, label: "All" },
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
  const bodyRef = useRef<HTMLDivElement>(null);
  // Undefined until the user picks one. Null is a pick too: every row.
  const [pickedFilter, setPickedFilter] = useState<DryRunFilter | undefined>(undefined);
  const [search, setSearch] = useState("");
  const [query, setQuery] = useState("");
  // Kept from when the dialog opened, so that the rows and the summary describe one scan.
  const [scanOptions] = useState(options);
  // The page behind the dialog stays live. Discard, for one, clears `dirty` and leaves these rows
  // as they were.
  const scanIsStale = JSON.stringify(scanOptions) !== JSON.stringify(options);

  const scan = useLibraryScan(scanOptions);

  useEffect(() => {
    const timer = setTimeout(() => setQuery(search), SEARCH_DEBOUNCE_MS);
    return () => clearTimeout(timer);
  }, [search]);

  // From the scan's summary, so a count does not move with the filter or as rows load.
  const counts = scan.summary;
  const filter = pickedFilter === undefined ? firstFilterWithRows(counts) : pickedFilter;

  return (
    <Dialog
      titleId={TITLE_ID}
      title="Dry run"
      describedById={DESC_ID}
      pending={renaming}
      onCancel={onClose}
      bodyRef={bodyRef}
      footer={
        <>
          {renaming && renameProgress ? (
            <div className="flex flex-col gap-2 text-sm text-secondary">
              <ProgressBar
                percent={progressPercent(renameProgress.progress)}
                label="Rename progress"
              />
              <div className="flex items-center justify-between gap-3">
                <span>
                  Renaming…{" "}
                  {renameProgress.subTask ?? `${progressPercent(renameProgress.progress)}%`}
                </span>
                <RenameEta etaSeconds={renameProgress.etaSeconds} />
              </div>
            </div>
          ) : null}

          {/* The rename uses the saved settings. Started from rows that show other settings, it would
              rename files that nobody previewed. */}
          {(dirty || scanIsStale) && scan.error === null ? (
            <p className="text-sm">
              <StatusText kind="warning" size="sm">
                {dirty
                  ? "Previewing unsaved settings. Renaming uses the saved ones."
                  : "Your settings changed after these rows were scanned. Run the dry run again."}
              </StatusText>
            </p>
          ) : null}

          <div className="flex justify-end gap-3">
            <Button variant="ghost" onClick={onClose} disabled={renaming}>
              Close
            </Button>
            <Button
              className={GROUPED_BUTTON_CLASS}
              onClick={onRenameAll}
              disabled={dirty || scanIsStale || renaming || !counts || counts.willChange === 0}
            >
              {renaming ? <Spinner /> : null}
              {renameLabel(counts?.willChange)}
            </Button>
          </div>
        </>
      }
    >
      {scan.error !== null && (
        <div className="mb-4">
          <ErrorBox>
            Couldn&apos;t finish the dry run: {scan.error}. Close this and run it again.
          </ErrorBox>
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
              <div id={DESC_ID} className="mb-4 grid grid-cols-2 gap-2 sm:flex sm:flex-wrap">
                {SEGMENTS.map((seg) => {
                  const n = rowsUnder(counts, seg.filter);
                  const active = filter === seg.filter;
                  if (n === 0 && seg.filter !== null) return null;
                  return (
                    <button
                      key={seg.label}
                      type="button"
                      onClick={() => setPickedFilter(seg.filter)}
                      aria-pressed={active}
                      className={`min-h-11 rounded-lg border px-3 py-1 text-xs font-medium sm:min-h-0 ${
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

              <div className="mb-3 flex items-center gap-2 rounded-lg border border-border bg-card px-3 sm:py-1.5">
                <Search className="h-4 w-4 shrink-0 text-muted" aria-hidden />
                <input
                  type="text"
                  value={search}
                  onChange={(e) => setSearch(e.target.value)}
                  placeholder={filterPlaceholder(rowsUnder(counts, filter))}
                  aria-label="Filter the dry-run rows"
                  className="min-h-11 w-full bg-transparent text-sm text-foreground outline-none placeholder:text-muted sm:min-h-0"
                />
                {search ? (
                  <button
                    type="button"
                    onClick={() => setSearch("")}
                    className="min-h-11 min-w-11 shrink-0 px-2 text-xs text-secondary hover:text-foreground sm:min-h-0 sm:min-w-0 sm:px-0"
                  >
                    Clear
                  </button>
                ) : null}
              </div>

              <DryRunRows
                dialogBodyRef={bodyRef}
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
    </Dialog>
  );
}

function firstFilterWithRows(counts: ScanSummaryView | null): DryRunFilter {
  if (counts === null) return null;
  return SEGMENTS.find(({ filter }) => rowsUnder(counts, filter) > 0)?.filter ?? null;
}

/** Without a number until the scan has one. */
function renameLabel(count: number | undefined): string {
  if (count === undefined) return "Rename files";
  return `Rename ${count} ${count === 1 ? "file" : "files"}`;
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
      Checking your library…
    </div>
  );
}

function RenameEta({ etaSeconds }: Readonly<{ etaSeconds?: number | null }>) {
  const eta = formatEta(etaSeconds);
  return eta ? <span className="text-secondary">{eta}</span> : null;
}
