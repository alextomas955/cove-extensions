/**
 * The panel the catalogue tab's add control opens: one row per way the connected instance can be
 * asked to add the entity, and a way out that sends nothing.
 *
 * Nothing leaves the browser from here. The chosen mode is handed back, and the row that asks for the
 * back catalogue is handed back only once the confirmation in front of it has been accepted.
 */
import { useState } from "react";
import { createPortal } from "react-dom";

import { ADD_TO_WHISPARR, BULK_CANCEL, BULK_CLOSE, allScenesConfirmation } from "../common/ui/copy";
import { ChoiceOverlay, type RowIcon } from "../common/ui/ChoiceOverlay";
import { VERB_GLYPH } from "../common/ui/verbGlyphs";
import type { MissingEntryMode, WhisparrEntityKind } from "../wire";
import { ConfirmDialog } from "@cove/runtime/components";
import type { MissingEntryChoice, MissingEntryRow } from "./missingEntryLogic";

// Every row here covers the one entity whose page the tab is open on.
const ONE_ENTITY = 1;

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
  onChoose,
}: Readonly<{
  kind: WhisparrEntityKind;
  choice: MissingEntryChoice;
  /** Where the add control that opened the panel is, so the panel opens beside it. */
  anchor: DOMRect;
  /** Called with the chosen mode, or with null when the reader leaves without choosing. */
  onChoose: (mode: MissingEntryMode | null) => void;
}>) {
  const [confirming, setConfirming] = useState<MissingEntryRow | null>(null);

  const rows: EntryChoiceRow[] = choice.rows.map((row) => ({
    ...row,
    key: row.mode,
    icon: ROW_ICON[row.mode],
  }));

  // Portaled for the reason the entity menu's own panel is: a host hero clips its children, and a
  // panel placed against the viewport would be cut to that rectangle rather than cover the page.
  return createPortal(
    confirming === null ? (
      <ChoiceOverlay<EntryChoiceRow>
        header={ADD_TO_WHISPARR}
        reason={choice.reason}
        rows={rows}
        cancelLabel={BULK_CANCEL}
        closeLabel={BULK_CLOSE}
        anchor={anchor}
        onChoose={(row) => {
          if (row === null) {
            onChoose(null);
            return;
          }

          if (row.addsTheBackCatalogue) {
            setConfirming(row);
            return;
          }

          onChoose(row.mode);
        }}
      />
    ) : (
      <ConfirmDialog
        open
        // Red, because no later choice takes back the scenes it marks wanted.
        destructive
        title={confirming.label}
        confirmLabel={confirming.label}
        message={allScenesConfirmation(ONE_ENTITY, kind)}
        onConfirm={() => {
          onChoose(confirming.mode);
        }}
        onCancel={() => {
          setConfirming(null);
        }}
      />
    ),
    document.body,
  );
}
