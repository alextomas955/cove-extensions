/**
 * Sticky rather than fixed, so at full scroll the bar sits below the page's last content and not
 * over it. It goes last in the page's root element, which is the block it sticks within.
 */
import type { ReactNode } from "react";

import { Button, GROUPED_BUTTON_CLASS } from "./fields";
import { Spinner, StatusText, type StatusKind } from "./feedback";

export type SaveOutcome =
  | { readonly kind: "none" }
  | { readonly kind: "saved"; readonly message: string }
  /** Saved without some of what it held, which the message names. */
  | { readonly kind: "partlySaved"; readonly message: string }
  | { readonly kind: "failed"; readonly message: string };

/** The bar covers the page's last lines for this long after a save. */
export const SAVED_REPORT_MS = 3000;

export interface SaveBarProps {
  dirty: boolean;
  saving: boolean;
  canSave: boolean;
  /**
   * False where there is nothing to take back, such as defaults in place of stored settings that
   * could not be read.
   */
  canDiscard?: boolean;
  onSave: () => void;
  onDiscard: () => void;
  summary: ReactNode;
  outcome: SaveOutcome;
}

const DOT_CLASS: Record<SaveOutcome["kind"], string> = {
  none: "bg-amber-400",
  saved: "bg-green-400",
  partlySaved: "bg-amber-400",
  failed: "",
};

const STATUS_KIND: Record<Exclude<SaveOutcome["kind"], "none">, StatusKind> = {
  saved: "success",
  partlySaved: "warning",
  failed: "error",
};

const landed = ({ kind }: SaveOutcome) => kind === "saved" || kind === "partlySaved";

// A failure stays until the next save answers. An unsaved edit hides a save that landed.
function reportOf(dirty: boolean, outcome: SaveOutcome): SaveOutcome {
  return dirty && landed(outcome) ? { kind: "none" } : outcome;
}

export function SaveBar({
  dirty,
  saving,
  canSave,
  canDiscard = true,
  onSave,
  onDiscard,
  summary,
  outcome,
}: Readonly<SaveBarProps>) {
  if (!dirty && outcome.kind === "none") return null;

  const report = reportOf(dirty, outcome);

  return (
    <div className="pointer-events-none sticky bottom-0 z-50 flex justify-center py-4">
      {/* Cove's stylesheet has no `py-3.5`. */}
      <div
        className="pointer-events-auto flex w-full max-w-3xl flex-wrap items-center gap-4 rounded-2xl border border-border bg-card px-5 shadow-lg"
        style={{ paddingTop: "0.875rem", paddingBottom: "0.875rem" }}
        aria-busy={saving}
      >
        {/* Cove uses `bg-red-400` only at 80% alpha, so its stylesheet has no full-strength class. */}
        <span
          className={`h-2 w-2 shrink-0 rounded-full ${DOT_CLASS[report.kind]}`}
          style={report.kind === "failed" ? { backgroundColor: "var(--color-red-400)" } : undefined}
        />
        {/* Without a minimum width a flex-1 item counts as zero, and the row never wraps. */}
        <div className="min-w-56 flex-1">
          {report.kind === "none" && summary}
          {/* Always mounted with the bar: a live region announces only text inserted after it is in
              the tree. */}
          <div role="status" aria-live="polite">
            {report.kind !== "none" && (
              <StatusText kind={STATUS_KIND[report.kind]}>{report.message}</StatusText>
            )}
          </div>
        </div>
        {!landed(report) && (
          <div className="ml-auto flex w-full shrink-0 items-center gap-3 sm:w-auto">
            {canDiscard ? (
              <Button
                variant="ghost"
                onClick={onDiscard}
                disabled={saving}
                className={GROUPED_BUTTON_CLASS}
              >
                Discard
              </Button>
            ) : null}
            <Button onClick={onSave} disabled={!canSave || saving} className={GROUPED_BUTTON_CLASS}>
              {saving ? <Spinner /> : null}
              Save changes
            </Button>
          </div>
        )}
      </div>
    </div>
  );
}
