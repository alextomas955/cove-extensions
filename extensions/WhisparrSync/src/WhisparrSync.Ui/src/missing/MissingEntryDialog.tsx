/**
 * The panel the catalogue tab's add control opens: one row per way the connected instance can be
 * asked to add the entity.
 *
 * Nothing leaves the browser from here. The chosen mode is handed back, and a row Cove cannot undo is
 * handed back only once the confirmation in front of it has been accepted.
 */
import { useState } from "react";

import { ADD_TO_WHISPARR, BULK_CLOSE } from "../common/ui/copy";
import { ChoiceOverlay, type RowIcon } from "../common/ui/ChoiceOverlay";
import { noticeTextOf } from "../common/ui/Notice";
import { PortaledConfirm } from "../common/ui/PortaledConfirm";
import { VERB_GLYPH } from "../common/ui/verbGlyphs";
import type { MissingEntryMode, WhisparrEntityKind } from "../wire";
import {
  ENTRY_CONFIRMATION,
  type MissingEntryChoice,
  type MissingEntryRow,
} from "./missingEntryLogic";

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
  choice,
  anchor,
  coveLinks,
  onChoose,
}: Readonly<{
  kind: WhisparrEntityKind;
  choice: MissingEntryChoice;
  /** Where the add control that opened the panel is, so the panel opens beside it. */
  anchor: DOMRect;
  /** False for an account Cove shows no settings page to. */
  coveLinks: boolean;
  /** Called with the chosen mode, or with null when the reader leaves without choosing. */
  onChoose: (mode: MissingEntryMode | null) => void;
}>) {
  const [confirming, setConfirming] = useState<{ row: MissingEntryRow; message: string } | null>(
    null,
  );

  const rows: EntryChoiceRow[] = choice.rows.map((row) => ({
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
      notice={
        choice.reason === null
          ? null
          : { kind: "box", tone: "problem", text: noticeTextOf(choice.reason) }
      }
      closeLabel={BULK_CLOSE}
      anchor={anchor}
      coveLinks={coveLinks}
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
