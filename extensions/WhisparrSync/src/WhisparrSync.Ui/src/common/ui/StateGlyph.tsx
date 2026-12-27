/** Hidden from a screen reader, because the label beside it carries the meaning. */
import {
  Ban,
  Bookmark,
  BookmarkMinus,
  Check,
  CircleAlert,
  CircleDashed,
  CircleHelp,
  HardDrive,
  Unlink,
} from "lucide-react";

// Cove serves lucide-react, so a name must exist in the module Cove serves and not only in the
// version installed here. `CircleHelp` does, `CircleQuestionMark` does not. A missing name takes
// the whole bundle down as it loads, and neither a build nor a typecheck sees it.
const GLYPH = {
  bookmark: Bookmark,
  bookmarkMinus: BookmarkMinus,
  circleDashed: CircleDashed,
  ban: Ban,
  circleQuestion: CircleHelp,
  hardDrive: HardDrive,
  unlink: Unlink,
  check: Check,
  circleAlert: CircleAlert,
} satisfies Record<string, typeof Bookmark>;

export type GlyphKey = keyof typeof GLYPH;

/** Drawn filled. */
const FILLED = new Set<GlyphKey>(["bookmark"]);

export function StateGlyph({
  iconKey,
  className = "h-3.5 w-3.5",
}: Readonly<{
  iconKey: GlyphKey;
  className?: string;
}>) {
  const Icon = GLYPH[iconKey];
  return (
    <Icon
      className={className}
      fill={FILLED.has(iconKey) ? "currentColor" : "none"}
      aria-hidden="true"
    />
  );
}
