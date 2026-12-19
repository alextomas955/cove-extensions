/**
 * The answer to a press, stated beside the control that was pressed.
 *
 * The live region is mounted before any answer arrives, because a screen reader announces a change
 * to a region it already knows and not a region that appears with its text in it.
 */
import { StatusText, type StatusKind } from "@cove-extensions/ui-shared";

import { PlaceSentence } from "./PlaceSentence";

export function OutcomeLine({
  kind,
  sentence,
  whisparrBase,
  className,
}: Readonly<{
  kind: StatusKind;
  /** Null while there is nothing to say. The region stays mounted and empty. */
  sentence: string | null;
  /** Where a browser opens Whisparr, on the settings page only. */
  whisparrBase?: string;
  className?: string;
}>) {
  return (
    <p role="status" aria-live="polite" className={className}>
      {sentence === null ? null : (
        <StatusText kind={kind}>
          <PlaceSentence sentence={sentence} whisparrBase={whisparrBase} />
        </StatusText>
      )}
    </p>
  );
}
