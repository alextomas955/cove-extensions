/** The choice the videos selection bar opens: the five scene rows, plus cancel. */
import { BULK_CANCEL, BULK_CLOSE, selectionMenuHeader } from "../common/ui/copy";
import { ChoiceOverlay, type RowIcon } from "../common/ui/ChoiceOverlay";
import { VERB_GLYPH } from "../common/ui/verbGlyphs";
import type { BatchMenuRow } from "./batchMenuLogic";

export function WhisparrBatchChooser({
  rows,
  count,
  reason,
  onChoose,
}: Readonly<{
  /** Empty when a refusal is being stated. */
  rows: readonly BatchMenuRow[];
  count: number;
  /** A refusal sentence, or null when rows are being offered. */
  reason: string | null;
  /** Called with null when the overlay is left without a choice. */
  onChoose: (row: BatchMenuRow | null) => void;
}>) {
  return (
    <ChoiceOverlay<BatchMenuRow & { icon: RowIcon }>
      header={selectionMenuHeader(count)}
      reason={reason}
      rows={rows.map((row) => ({ ...row, icon: VERB_GLYPH[row.verb] }))}
      cancelLabel={BULK_CANCEL}
      closeLabel={BULK_CLOSE}
      onChoose={onChoose}
    />
  );
}
