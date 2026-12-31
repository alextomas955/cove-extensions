/**
 * Sends nothing. The chosen mode is handed back, and one that starts downloads only once it is
 * confirmed.
 */
import { useState } from "react";

import { AllScenesConfirm } from "../common/ui/AllScenesConfirm";
import { ChoiceOverlay, type RowIcon } from "../common/ui/ChoiceOverlay";
import { newReleasesConfirmation } from "../common/ui/copy";
import { PortaledConfirm } from "../common/ui/PortaledConfirm";
import { VERB_GLYPH } from "../common/ui/verbGlyphs";
import type { MetadataSource, MissingEntryMode, WhisparrEntityKind } from "../wire";
import { ADD_TO_WHISPARR } from "./missingCopy";
import { missingEntryRows, type MissingEntryRow } from "./missingEntry";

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
  coveId,
  source,
  downloadsPaused,
  anchor,
  onChoose,
}: Readonly<{
  kind: WhisparrEntityKind;
  coveId: number;
  /** The one Whisparr uses. Null where it was not read. */
  source: MetadataSource | null;
  downloadsPaused: boolean;
  anchor: HTMLElement;
  /** Null when the user leaves without choosing. */
  onChoose: (mode: MissingEntryMode | null) => void;
}>) {
  const [confirming, setConfirming] = useState<MissingEntryRow | null>(null);

  const rows: EntryChoiceRow[] = missingEntryRows(kind).map((row) => ({
    ...row,
    key: row.mode,
    icon: ROW_ICON[row.mode],
  }));

  if (confirming?.mode === "monitorAllScenes") {
    return (
      <AllScenesConfirm
        kind={kind}
        entityIds={[coveId]}
        source={source}
        downloadsPaused={downloadsPaused}
        onConfirm={() => onChoose("monitorAllScenes")}
        onCancel={() => setConfirming(null)}
      />
    );
  }

  if (confirming !== null) {
    return (
      <PortaledConfirm
        label={confirming.label}
        message={newReleasesConfirmation(1, kind)}
        destructive={false}
        onConfirm={() => onChoose(confirming.mode)}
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
        if (row === null) onChoose(null);
        else if (row.mode === "trackOnly") onChoose(row.mode);
        else setConfirming(row);
      }}
    />
  );
}
