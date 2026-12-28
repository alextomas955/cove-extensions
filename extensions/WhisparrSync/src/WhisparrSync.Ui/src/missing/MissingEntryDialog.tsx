/**
 * Sends nothing. The chosen mode is handed back, and one Cove cannot undo only once it is
 * confirmed.
 */
import { useState } from "react";

import { ChoiceOverlay, type RowIcon } from "../common/ui/ChoiceOverlay";
import { PortaledConfirm } from "../common/ui/PortaledConfirm";
import { VERB_GLYPH } from "../common/ui/verbGlyphs";
import type { MissingEntryMode, WhisparrEntityKind } from "../wire";
import { ADD_TO_WHISPARR } from "./missingCopy";
import { ENTRY_CONFIRMATION, missingEntryRows, type MissingEntryRow } from "./missingEntryLogic";

const ROW_ICON: Record<MissingEntryMode, RowIcon> = {
  trackOnly: VERB_GLYPH.add,
  monitorNewReleases: VERB_GLYPH.monitorNewReleases,
  monitorAllScenes: VERB_GLYPH.monitorBackCatalogue,
};

type EntryChoiceRow = MissingEntryRow & {
  readonly key: string;
  readonly icon: RowIcon;
};

export function MissingEntryDialog({
  kind,
  source,
  anchor,
  onChoose,
}: Readonly<{
  kind: WhisparrEntityKind;
  /** The name of the metadata source. */
  source: string;
  anchor: HTMLElement;
  /** Null when the user leaves without choosing. */
  onChoose: (mode: MissingEntryMode | null) => void;
}>) {
  const [confirming, setConfirming] = useState<{ row: MissingEntryRow; message: string } | null>(
    null,
  );

  const rows: EntryChoiceRow[] = missingEntryRows(kind).map((row) => ({
    ...row,
    key: row.mode,
    icon: ROW_ICON[row.mode],
  }));

  if (confirming !== null) {
    return (
      <PortaledConfirm
        label={confirming.row.label}
        message={confirming.message}
        // Cove cannot take a studio's older scenes off Whisparr's exclusion list.
        destructive={kind === "studio" && confirming.row.mode === "monitorNewReleases"}
        onConfirm={() => onChoose(confirming.row.mode)}
        onCancel={() => setConfirming(null)}
      />
    );
  }

  return (
    <ChoiceOverlay<EntryChoiceRow>
      name={ADD_TO_WHISPARR}
      rows={rows}
      notice={null}
      anchor={anchor}
      onChoose={(row) => {
        if (row === null) {
          onChoose(null);
          return;
        }

        const message = ENTRY_CONFIRMATION[row.mode]?.(kind, source) ?? null;
        if (message !== null) {
          setConfirming({ row, message });
          return;
        }

        onChoose(row.mode);
      }}
    />
  );
}
