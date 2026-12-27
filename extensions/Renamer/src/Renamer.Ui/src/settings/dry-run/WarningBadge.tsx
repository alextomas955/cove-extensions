/**
 * Per-row status pill. Which pills a row earns is warningBadgeLogic.ts's decision.
 *
 * Colour is never the only signal: an amber or red badge leads with an `AlertTriangle` glyph and
 * always carries text.
 */
import { AlertTriangle } from "lucide-react";
import { StatusPill } from "@cove-extensions/ui-shared";

import { badgesFor, type Badge, type Badgeable } from "./warningBadgeLogic";

function Pill({ badge }: Readonly<{ badge: Badge }>) {
  const showGlyph = badge.variant === "amber" || badge.variant === "red";
  return (
    <StatusPill
      variant={badge.variant}
      icon={showGlyph ? <AlertTriangle className="h-3 w-3" /> : undefined}
    >
      <span className="font-medium">{badge.label}</span>
    </StatusPill>
  );
}

export function WarningBadges({ item }: Readonly<{ item: Badgeable }>) {
  const badges = badgesFor(item);
  if (badges.length === 0) return null;
  return (
    <span className="inline-flex flex-wrap gap-1">
      {badges.map((b) => (
        <Pill key={b.label} badge={b} />
      ))}
    </span>
  );
}
