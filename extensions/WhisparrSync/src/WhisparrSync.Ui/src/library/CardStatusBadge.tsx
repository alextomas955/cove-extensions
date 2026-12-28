import type { CSSProperties, ReactElement } from "react";

import { NotLinkedChip, StateChip } from "../common/ui/StateChip";
import { StateGlyph } from "../common/ui/StateGlyph";
import { FILE_MARKER } from "../common/ui/stateVocabularyLogic";
import { WorkingChip } from "../common/ui/WorkingChip";
import type { LibraryCardKind } from "../wire";
import type { CardStatus } from "./cardStatusStore";
import { useLibraryStatusOn } from "./libraryToggleStore";
import { useCardStatus } from "./useCardStatus";
import { notLinkedReason } from "./libraryCopy";

// Cove mounts the slot bare on a video card, so the badge draws the card body's own padding. The
// studio and performer tiles already pad the slot.
const BADGE_CLASS: Record<LibraryCardKind, string> = {
  video: "flex flex-wrap items-center gap-1.5 border-t border-border/50 px-2.5 py-1.5",
  studio: "flex flex-wrap items-center gap-1.5",
  performer: "flex flex-wrap items-center gap-1.5",
};

// The height of a pill, so the line is as high empty as it is with a badge in it.
const LINE_STYLE: CSSProperties = { boxSizing: "content-box", minHeight: 22 };

type Card = Readonly<{ kind: LibraryCardKind; coveId: number }>;

function CardStatusBadge(card: Readonly<Card>) {
  return useLibraryStatusOn() && <ShownCardStatus {...card} />;
}

function ShownCardStatus({ kind, coveId }: Readonly<Card>) {
  const status = useCardStatus(kind, coveId);
  const chip = chipFor(kind, status);

  if (chip === null && !status.keepsLine) {
    return null;
  }

  return (
    <div className={BADGE_CLASS[kind]} style={LINE_STYLE}>
      {chip}
    </div>
  );
}

// What is happening now outranks what was last read.
function chipFor(
  kind: LibraryCardKind,
  { reading, settled, running, pageRefused, source }: CardStatus,
): ReactElement | null {
  if (running) return <WorkingChip />;

  // The row counts an unknown reading, so the card carries the mark. A page that could not be read
  // whole has its reason stated once on the row instead.
  if (reading !== null && !(pageRefused && reading.state === "statusUnknown")) {
    return (
      <>
        <StateChip state={reading.state} />
        {reading.inLibrary === true && <DownloadedMark />}
      </>
    );
  }

  // "Not linked" here would report a failed read as a fact about the library.
  if (pageRefused || !settled) return null;

  // Drawn rather than left blank, because a blank card cannot be told from one still being read.
  // The reason is a hover title and not a control, because a click on the card selects it.
  const reason = notLinkedReason(kind, source);
  return (
    <span title={reason} className="inline-flex rounded-full">
      <NotLinkedChip />
      <span className="sr-only">{reason}</span>
    </span>
  );
}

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

// Cove spreads its slot context as top-level props, so a read through a nested context object
// throws into the card's error boundary.

export function WhisparrVideoCardBadge({ video }: Readonly<{ video: { id: number } }>) {
  return <CardStatusBadge kind="video" coveId={video.id} />;
}

export function WhisparrStudioCardBadge({ studio }: Readonly<{ studio: { id: number } }>) {
  return <CardStatusBadge kind="studio" coveId={studio.id} />;
}

export function WhisparrPerformerCardBadge({ performer }: Readonly<{ performer: { id: number } }>) {
  return <CardStatusBadge kind="performer" coveId={performer.id} />;
}
