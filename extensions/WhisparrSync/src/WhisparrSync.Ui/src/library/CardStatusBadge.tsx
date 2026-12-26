/**
 * The Whisparr status on one library card, for all three card kinds.
 *
 * The host clips this box, so a narrow card wraps the badge and the Downloaded mark over two lines.
 * A card with no reading makes no claim; the reason is stated once for the page on the row above the
 * cards.
 */
import { useId, type CSSProperties, type ReactElement, type ReactNode } from "react";

import { NotLinkedChip, StateChip } from "../common/ui/StateChip";
import { StateGlyph } from "../common/ui/StateGlyph";
import { FILE_MARKER } from "../common/ui/stateVocabularyLogic";
import { WorkingChip } from "../common/ui/WorkingChip";
import type { LibraryCardKind } from "../wire";
import type { CardStatus } from "./cardStatusStore";
import { useLibraryStatusOn } from "./libraryToggleStore";
import { useCardStatus } from "./useCardStatus";
import { notLinkedReason } from "./libraryCopy";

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
 * A mark whose reason a keyboard or touch reader can reach: a button with nothing to press, which
 * takes focus and is described by the reason. The reason is also its hover title.
 */
function ReasonedMark({ reason, children }: Readonly<{ reason: string; children: ReactNode }>) {
  const reasonId = useId();
  return (
    <>
      <button
        type="button"
        aria-disabled="true"
        aria-describedby={reasonId}
        title={reason}
        // `no-glass` opts out of the hover look the host's themes give a button, and the cursor out of
        // the pointer it gives every one.
        className="no-glass inline-flex rounded-full"
        style={{ cursor: "inherit" }}
      >
        {children}
      </button>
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

// In the order a reader needs it: what is happening now outranks what was last read. Null draws
// nothing, while the read is still in flight or where the page could not be answered for.
function chipFor(
  kind: LibraryCardKind,
  { reading, settled, running, pageRefused, source }: CardStatus,
): ReactElement | null {
  if (running) return <WorkingChip />;

  // An unknown reading is a state here too, so the card the row counts as Unknown carries the mark.
  // A page that could not be read whole has its reason stated once on the row instead.
  if (reading !== null && !(pageRefused && reading.state === "statusUnknown")) {
    return (
      <>
        <StateChip state={reading.state} />
        {reading.inLibrary === true && <DownloadedMark />}
      </>
    );
  }

  // A page nothing answered for establishes nothing about any card. Saying "not linked" there would
  // report a read that failed as a fact about the library.
  if (pageRefused || !settled) return null;

  // Not a state the instance is in: the library carries no ID Whisparr could name this entity by,
  // so the instance was never asked. Drawn rather than left blank, because a card with no badge
  // among cards that have one cannot be told from one still being read.
  return (
    <ReasonedMark reason={notLinkedReason(kind, source)}>
      <NotLinkedChip />
    </ReasonedMark>
  );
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
