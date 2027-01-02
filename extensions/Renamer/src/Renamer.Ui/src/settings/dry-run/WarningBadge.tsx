import { AlertTriangle } from "lucide-react";
import { StatusPill } from "@cove-extensions/ui-shared";

import { badgesFor, mostSeriousFirst, type Badge, type Badgeable } from "./rowBadges";

function Pill({ badge, truncate = false }: Readonly<{ badge: Badge; truncate?: boolean }>) {
  const showGlyph = badge.variant === "amber" || badge.variant === "red";
  return (
    <StatusPill
      variant={badge.variant}
      icon={showGlyph ? <AlertTriangle className="h-3 w-3 shrink-0" /> : undefined}
      truncate={truncate}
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

/** For a row of one line: the most serious badge, and how many more there are. */
export function WarningBadgesOnOneLine({ item }: Readonly<{ item: Badgeable }>) {
  const badges = mostSeriousFirst(badgesFor(item));
  if (badges.length === 0) return null;
  const [first, ...others] = badges;
  const otherLabels = others.map((b) => b.label);
  return (
    <span
      className="flex min-w-0 items-center gap-1"
      title={[first.label, ...otherLabels].join("\n")}
    >
      <Pill badge={first} truncate />
      {others.length > 0 ? (
        <>
          <span
            aria-hidden="true"
            className="shrink-0 rounded-full border border-border px-1.5 py-0.5 text-xs text-secondary"
          >
            +{others.length}
          </span>
          <span className="sr-only">Also: {otherLabels.join(". ")}.</span>
        </>
      ) : null}
    </span>
  );
}
