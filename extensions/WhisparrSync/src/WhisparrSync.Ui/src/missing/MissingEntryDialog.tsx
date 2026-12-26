/**
 * The panel the catalogue tab's add control opens: one row per way Whisparr can be asked to add the
 * entity.
 *
 * Nothing leaves the browser from here. The chosen mode is handed back, and a row Cove cannot undo is
 * handed back only once the confirmation in front of it has been accepted.
 */
import { useState } from "react";

import { ADD_TO_WHISPARR } from "../common/ui/copy";
import { ChoiceOverlay, type RowIcon } from "../common/ui/ChoiceOverlay";
import { PortaledConfirm } from "../common/ui/PortaledConfirm";
import { VERB_GLYPH } from "../common/ui/verbGlyphs";
import type { MissingEntryMode, WhisparrEntityKind } from "../wire";
import { ENTRY_CONFIRMATION, missingEntryRows, type MissingEntryRow } from "./missingEntryLogic";

// The verb each row carries, so a mode keeps the shape it has in the entity menu.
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
  anchor,
  onChoose,
}: Readonly<{
  kind: WhisparrEntityKind;
  /** The add control that opened the panel, so the panel opens beside it. */
  anchor: HTMLElement;
  /** Called with the chosen mode, or with null when the reader leaves without choosing. */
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
        // Cove cannot take the older scenes off Whisparr's exclusion list.
        destructive={confirming.row.mode === "monitorNewReleases"}
        onConfirm={() => {
          onChoose(confirming.row.mode);
        }}
        onCancel={() => {
          setConfirming(null);
        }}
      />
    );
  }

  return (
    <ChoiceOverlay<EntryChoiceRow>
      name={ADD_TO_WHISPARR}
      rows={rows}
      notice={null}
      anchor={anchor}
      // Only a notice holds a link.
      coveLinks={false}
      onChoose={(row) => {
        if (row === null) {
          onChoose(null);
          return;
        }

        const message = ENTRY_CONFIRMATION[row.mode]?.(kind) ?? null;
        if (message !== null) {
          setConfirming({ row, message });
          return;
        }

        onChoose(row.mode);
      }}
    />
  );
}
