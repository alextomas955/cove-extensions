/**
 * The live region is mounted before any answer arrives, because a screen reader announces a change
 * to a region it already knows and not a region that appears with its text in it.
 */
import { MarkedLine, type LineMark } from "./MarkedLine";

export interface Outcome {
  readonly mark: LineMark;
  readonly sentence: string;
  /** The words of the sentence that change while it stands. Their changes are not read out. */
  readonly figures?: string;
}

export function OutcomeLine({
  outcome,
  size,
  whisparrBase,
  className,
}: Readonly<{
  /** Null keeps the region mounted and empty. */
  outcome: Outcome | null;
  size?: "xs" | "sm";
  /** Known on the settings page only. */
  whisparrBase?: string;
  className?: string;
}>) {
  return (
    <p role="status" aria-live="polite" className={className}>
      {outcome === null ? null : (
        <MarkedLine
          mark={outcome.mark}
          sentence={outcome.sentence}
          figures={outcome.figures}
          size={size}
          whisparrBase={whisparrBase}
        />
      )}
    </p>
  );
}
