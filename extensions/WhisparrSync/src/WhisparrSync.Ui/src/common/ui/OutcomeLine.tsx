/**
 * The answer to a press, stated beside the control that was pressed.
 *
 * The live region is mounted before any answer arrives, because a screen reader announces a change
 * to a region it already knows and not a region that appears with its text in it.
 */
import { StatusText, type StatusKind } from "@cove-extensions/ui-shared";

import { MarkedLine, type LineMark } from "./MarkedLine";
import { PlaceSentence } from "./PlaceSentence";

/** What a press came to. */
export interface Outcome {
  readonly mark: LineMark;
  readonly sentence: string;
}

/** An outcome as its mark beside plain text. */
export function MarkedOutcomeLine({
  outcome,
  coveLinks,
  size = "sm",
}: Readonly<{
  /** Null while there is nothing to say. The region stays mounted and empty. */
  outcome: Outcome | null;
  /** False for an account Cove shows no settings page to. */
  coveLinks: boolean;
  size?: "xs" | "sm";
}>) {
  return (
    <p role="status" aria-live="polite">
      {outcome === null ? null : (
        <MarkedLine
          mark={outcome.mark}
          sentence={outcome.sentence}
          coveLinks={coveLinks}
          size={size}
        />
      )}
    </p>
  );
}

/** What a press came to, in the kinds the shared status text draws. */
export interface StatusOutcome {
  readonly kind: StatusKind;
  readonly sentence: string;
}

export function OutcomeLine({
  kind,
  sentence,
  whisparrBase,
  coveLinks,
  className,
}: Readonly<{
  kind: StatusKind;
  /** Null while there is nothing to say. The region stays mounted and empty. */
  sentence: string | null;
  /** Where a browser opens Whisparr, on the settings page only. */
  whisparrBase?: string;
  /** False for an account Cove shows no settings page to. */
  coveLinks: boolean;
  className?: string;
}>) {
  return (
    <p role="status" aria-live="polite" className={className}>
      {sentence === null ? null : (
        <StatusText kind={kind}>
          <PlaceSentence sentence={sentence} whisparrBase={whisparrBase} coveLinks={coveLinks} />
        </StatusText>
      )}
    </p>
  );
}
