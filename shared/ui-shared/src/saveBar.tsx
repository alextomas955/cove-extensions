/**
 * The settings save bar: held to the bottom of the viewport, shown only while something is unsaved
 * or the last save is still being reported. It is sticky rather than fixed, so at full scroll it
 * sits below the page's last content instead of over it, however tall a narrow screen makes it. It
 * goes last in the page's root element, which is the block it sticks within.
 *
 * The bar states what a page holds and what the last save did; the page supplies both. Each state
 * carries its own sentence beside the dot, so nothing here is signalled by colour alone.
 */
import type { ReactNode } from "react";

import { Button } from "./fields";
import { Spinner, StatusText, type StatusKind } from "./feedback";

/** What the last save did, and what the bar says about it. */
export type SaveOutcome =
  | { readonly kind: "none" }
  | { readonly kind: "saved"; readonly message: string }
  /** The save landed without some of what it held, which the message names. */
  | { readonly kind: "partlySaved"; readonly message: string }
  | { readonly kind: "failed"; readonly message: string };

/** How long a page reports a save that landed whole. The bar covers the page's last lines meanwhile. */
export const SAVED_REPORT_MS = 3000;

export interface SaveBarProps {
  /** Whether the page holds something the stored settings do not. */
  dirty: boolean;
  saving: boolean;
  canSave: boolean;
  /**
   * False when the page offers a save with nothing to take back, such as defaults standing in for
   * stored settings it could not read. The bar then offers Save alone.
   */
  canDiscard?: boolean;
  onSave: () => void;
  onDiscard: () => void;
  /** Drawn while there is nothing to report about a save. */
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

// A failure holds the bar until the next save answers. A live edit outranks a save that landed, so
// the bar never reports a save while something is unsaved.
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
}: SaveBarProps) {
  if (!dirty && outcome.kind === "none") return null;

  const report = reportOf(dirty, outcome);

  return (
    <div className="pointer-events-none sticky bottom-0 z-50 flex justify-center py-4">
      {/* py-3.5 is host-absent (Cove's own UI never uses it, so its prebuilt bundle omits it);
          inline the 0.875rem padding instead of shipping CSS. */}
      <div
        className="pointer-events-auto flex w-full max-w-3xl flex-wrap items-center gap-4 rounded-2xl border border-border bg-card px-5 shadow-lg"
        style={{ paddingTop: "0.875rem", paddingBottom: "0.875rem" }}
        aria-busy={saving}
      >
        {/* Cove's own UI writes the red-400 fill only at 80% alpha, so its prebuilt stylesheet omits
            the full-strength utility and the error dot resolved to no fill. The colour scale's custom
            property is declared whether or not a utility using it is, so inline the tone off that. */}
        <span
          className={`h-2 w-2 shrink-0 rounded-full ${DOT_CLASS[report.kind]}`}
          style={report.kind === "failed" ? { backgroundColor: "var(--color-red-400)" } : undefined}
        />
        {/* The minimum width is what makes the controls wrap below the sentence on a narrow screen:
            with no minimum, a flex-1 item counts as zero width and the row never wraps. */}
        <div className="min-w-56 flex-1">
          {report.kind === "none" && summary}
          {/* Mounted with the bar and empty until a save answers: a live region announces only text
              inserted after it is in the tree. */}
          <div role="status" aria-live="polite">
            {report.kind !== "none" && (
              <StatusText kind={STATUS_KIND[report.kind]}>{report.message}</StatusText>
            )}
          </div>
        </div>
        {!landed(report) && (
          <div className="ml-auto flex shrink-0 items-center gap-3">
            {canDiscard ? (
              <Button variant="ghost" onClick={onDiscard} disabled={saving}>
                Discard
              </Button>
            ) : null}
            <Button onClick={onSave} disabled={!canSave || saving}>
              {saving ? <Spinner /> : null}
              Save changes
            </Button>
          </div>
        )}
      </div>
    </div>
  );
}
