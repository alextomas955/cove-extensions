/** The choice a selection bar's handler opens over the selected entities. */
import { createElement } from "react";
import { presentOverlay } from "@cove-extensions/ui-shared";

import { BULK_CANCEL, BULK_CLOSE, selectionMenuHeader } from "./copy";
import { ChoiceOverlay, type ChoiceRow } from "./ChoiceOverlay";

/**
 * Offers `rows` over a selection of `count`, or states `reason` with nothing to choose when there
 * are none.
 *
 * @returns the chosen row, or null when the reader leaves without choosing
 */
export function chooseForSelection<TRow extends ChoiceRow>(
  rows: readonly TRow[],
  count: number,
  reason: string | null,
): Promise<TRow | null> {
  return presentOverlay<TRow>((finish) =>
    createElement(ChoiceOverlay<TRow>, {
      header: selectionMenuHeader(count),
      reason,
      rows,
      cancelLabel: BULK_CANCEL,
      closeLabel: BULK_CLOSE,
      onChoose: finish,
    }),
  );
}
