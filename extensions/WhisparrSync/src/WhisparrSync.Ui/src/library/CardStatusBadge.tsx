/**
 * The Whisparr status on one library card, for all three card kinds.
 *
 * The host clips this box, so a narrow card wraps the badge and the Downloaded mark over two lines.
 * A card with no reading makes no claim; the reason is stated once for the page on the row above the
 * cards.
 */
import { useId, type CSSProperties, type ReactNode } from "react";

import { notLinkedReason } from "../common/ui/copy";
import { NotLinkedChip, StateChip } from "../common/ui/StateChip";
import { StateGlyph } from "../common/ui/StateGlyph";
import { FILE_MARKER } from "../common/ui/stateVocabularyLogic";
import { WorkingChip } from "../common/ui/WorkingChip";
import type { LibraryCardKind, LibraryCardReading } from "../wire";
import { badgeChipFor, type BadgeChip } from "./badgeChipLogic";
import { useLibraryStatusOn } from "./libraryToggleStore";
import { useCardStatus } from "./useCardStatus";

// The video card mounts the slot bare, so the badge draws the card body's own padding and its
// left edge lines up with the title. The studio and performer tiles already pad the slot.
const BADGE_CLASS: Record<LibraryCardKind, string> = {
  video: "flex flex-wrap items-center gap-1.5 border-t border-border/50 px-2.5 py-1.5",
  studio: "flex flex-wrap items-center gap-1.5",
  performer: "flex flex-wrap items-center gap-1.5",
};

// The height of a pill, so the line is as high empty as it is with a badge in it.
const LINE_STYLE: CSSProperties = { boxSizing: "content-box", minHeight: 22 };

/**
 * A mark whose reason a keyboard or touch reader can reach: it takes focus and is described by the
 * reason, which is also its hover title.
 */
function ReasonedMark({ reason, children }: Readonly<{ reason: string; children: ReactNode }>) {
  const reasonId = useId();
  return (
    <>
      <span
        tabIndex={0}
        aria-describedby={reasonId}
        title={reason}
        className="inline-flex rounded-full"
      >
        {children}
      </span>
      <span id={reasonId} className="sr-only">
        {reason}
      </span>
    </>
  );
}

type Card = Readonly<{ kind: LibraryCardKind; coveId: number }>;

function CardStatusBadge(card: Card) {
  return useLibraryStatusOn() && <ShownCardStatus {...card} />;
}

function ShownCardStatus({ kind, coveId }: Card) {
  const { reading, settled, running, pageRefused, keepsLine, source } = useCardStatus(kind, coveId);

  const chip = badgeChipFor({ running, settled, state: reading?.state ?? null, pageRefused });

  if (chip === null && !keepsLine) {
    return null;
  }

  return (
    <div className={BADGE_CLASS[kind]} style={LINE_STYLE}>
      <Chip chip={chip} reading={reading} reason={notLinkedReason(kind, source)} />
    </div>
  );
}

function Chip({
  chip,
  reading,
  reason,
}: Readonly<{
  chip: BadgeChip;
  reading: LibraryCardReading | null;
  /** Why Whisparr was not asked, which the `notLinked` chip states. */
  reason: string;
}>) {
  switch (chip) {
    case null:
      return null;
    case "working":
      return <WorkingChip />;
    // Not a state the instance is in: the library carries no ID Whisparr could name this entity by,
    // so the instance was never asked. Drawn rather than left blank, because a card with no badge
    // among cards that have one cannot be told from one still being read.
    case "notLinked":
      return (
        <ReasonedMark reason={reason}>
          <NotLinkedChip />
        </ReasonedMark>
      );
    case "state":
      return (
        reading !== null && (
          <>
            <StateChip state={reading.state} />
            {reading.inLibrary === true && <DownloadedMark />}
          </>
        )
      );
  }
}

/** That Whisparr has the file, or how many files it has. */
export function DownloadedMark({ count }: Readonly<{ count?: number }>) {
  return (
    <span className="inline-flex items-center gap-1 text-xs text-secondary">
      <StateGlyph iconKey={FILE_MARKER.iconKey} />
      {count === undefined ? null : (
        <span className="font-semibold tabular-nums text-foreground">{count}</span>
      )}
      {FILE_MARKER.label}
    </span>
  );
}

// The host spreads its slot context as top-level props, so a read through a nested context object
// throws into the card's error boundary. Only the Cove id is read; the identity the host object also
// carries is re-resolved on the server.

export function WhisparrVideoCardBadge({ video }: Readonly<{ video: { id: number } }>) {
  return <CardStatusBadge kind="video" coveId={video.id} />;
}

export function WhisparrStudioCardBadge({ studio }: Readonly<{ studio: { id: number } }>) {
  return <CardStatusBadge kind="studio" coveId={studio.id} />;
}

export function WhisparrPerformerCardBadge({ performer }: Readonly<{ performer: { id: number } }>) {
  return <CardStatusBadge kind="performer" coveId={performer.id} />;
}
