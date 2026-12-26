/** The pill that states what a library folder needs from the reader. */
import { StatusPill } from "@cove-extensions/ui-shared";

import { StateGlyph, type GlyphKey } from "../common/ui/StateGlyph";
import { FOLDER_AGREEMENT_NEEDS_A_PATH, FOLDER_AGREEMENT_NOTHING_TO_SETTLE } from "./settingsCopy";
import type { FolderNeed } from "./folderAgreementLogic";

// A tint and a mark, never a tint alone: every other status pill the product draws carries one.
const PILL_FACE: Record<FolderNeed, { variant: "amber" | "gray"; glyph: GlyphKey }> = {
  needsPath: { variant: "amber", glyph: "circleAlert" },
  needsScannedVideo: { variant: "gray", glyph: "circleDashed" },
};

const NEED_LABELS: Record<FolderNeed, string> = {
  needsPath: FOLDER_AGREEMENT_NEEDS_A_PATH,
  needsScannedVideo: FOLDER_AGREEMENT_NOTHING_TO_SETTLE,
};

/** What a folder, or how many of them, need from the reader. */
export function FolderNeedPill({
  need,
  children = NEED_LABELS[need],
}: Readonly<{ need: FolderNeed; children?: string }>) {
  const { variant, glyph } = PILL_FACE[need];
  return (
    <StatusPill variant={variant} shape="tag" icon={<StateGlyph iconKey={glyph} />}>
      {children}
    </StatusPill>
  );
}
