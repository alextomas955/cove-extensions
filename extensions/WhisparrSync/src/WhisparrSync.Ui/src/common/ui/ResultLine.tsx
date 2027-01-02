/** What a run comes to, in one line. The user can dismiss it once the run is over. */
import { X } from "lucide-react";

import { outcomeOf, type Run } from "../lib/run";
import { DISMISS } from "./copy";
import { LineText } from "./LineText";
import { Mark } from "./MarkedLine";

export function ResultLine({
  result,
  onDismiss,
}: Readonly<{
  /** Null keeps the live region, which has to be there before its text arrives. */
  result: { readonly title: string; readonly run: Run } | null;
  onDismiss: () => void;
}>) {
  const outcome = result === null ? null : outcomeOf(result.run);
  return (
    <div
      className={
        result === null
          ? undefined
          : "flex items-start gap-2 rounded-lg border border-border bg-card/80 px-3 py-2 text-xs text-secondary"
      }
    >
      <div role="status" aria-live="polite" className="flex min-w-0 flex-1 items-start gap-2">
        {result !== null && outcome !== null && (
          <>
            <Mark mark={outcome.mark} className="mt-0.5 h-3.5 w-3.5 shrink-0" />
            <p className="min-w-0 flex-1" style={{ overflowWrap: "anywhere" }}>
              <span className="font-medium text-foreground">{result.title}:</span>{" "}
              <LineText sentence={outcome.sentence} figures={outcome.figures} />
            </p>
          </>
        )}
      </div>
      {result !== null && result.run.kind !== "underWay" && (
        // The button is larger than its place on a phone, so the line keeps its height.
        <span
          className="flex h-6 w-6 shrink-0 items-center justify-center"
          style={{ margin: "-4px" }}
        >
          <button
            type="button"
            aria-label={DISMISS}
            title={DISMISS}
            className="inline-flex h-11 w-11 shrink-0 items-center justify-center rounded text-secondary hover:text-foreground focus:outline-none focus:ring-2 focus:ring-accent sm:h-6 sm:w-6"
            onClick={onDismiss}
          >
            <X className="h-3.5 w-3.5" aria-hidden="true" />
          </button>
        </span>
      )}
    </div>
  );
}
