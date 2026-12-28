import { StatusPill } from "@cove-extensions/ui-shared";

import { StateGlyph, type GlyphKey } from "../../common/ui/StateGlyph";
import { FOLDER_AGREEMENT_NEEDS_A_PATH, FOLDER_AGREEMENT_NEEDS_A_VIDEO } from "./libraryPathsCopy";
import type { FolderNeed } from "./folderAgreementLogic";

const PILL_FACE: Record<FolderNeed, { variant: "amber" | "gray"; glyph: GlyphKey }> = {
  needsPath: { variant: "amber", glyph: "circleAlert" },
  needsScannedVideo: { variant: "gray", glyph: "circleDashed" },
};

const NEED_LABELS: Record<FolderNeed, string> = {
  needsPath: FOLDER_AGREEMENT_NEEDS_A_PATH,
  needsScannedVideo: FOLDER_AGREEMENT_NEEDS_A_VIDEO,
};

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
