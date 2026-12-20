/**
 * The panel the catalogue tab's add control opens: one row per way the connected instance can be
 * asked to add the entity.
 *
 * Nothing leaves the browser from here. The chosen mode is handed back, and the row that asks for the
 * back catalogue is handed back only once the confirmation in front of it has been accepted.
 */
import { useState } from "react";

import { ADD_TO_WHISPARR, BULK_CLOSE, allScenesConfirmation } from "../common/ui/copy";
import { ChoiceOverlay, type RowIcon } from "../common/ui/ChoiceOverlay";
import { PortaledConfirm } from "../common/ui/PortaledConfirm";
import { VERB_GLYPH } from "../common/ui/verbGlyphs";
import type { MissingEntryMode, WhisparrEntityKind } from "../wire";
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
  const [confirming, setConfirming] = useState<MissingEntryRow | null>(null);

  const rows: EntryChoiceRow[] = choice.rows.map((row) => ({
    ...row,
    key: row.mode,
    icon: ROW_ICON[row.mode],
  }));

  if (confirming !== null) {
    return (
      <PortaledConfirm
        label={confirming.label}
        message={allScenesConfirmation(ONE_ENTITY, kind)}
        // No later choice takes back the scenes it marks wanted.
        destructive
        onConfirm={() => {
          onChoose(confirming.mode);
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
      notice={choice.reason === null ? null : { kind: "warning", sentence: choice.reason }}
      closeLabel={BULK_CLOSE}
      anchor={anchor}
      coveLinks={coveLinks}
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
  );
}
