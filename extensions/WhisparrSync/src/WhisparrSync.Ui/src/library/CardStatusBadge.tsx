/**
 * The Whisparr status on one library card, for all three card kinds.
 *
 * The host clips this box, so the badge is one row and never wraps. A card with no reading draws
 * nothing; the reason is stated once for the page on the row above the cards.
 */
import { useId, type ReactNode } from "react";
import { StatusPill } from "@cove-extensions/ui-shared";

import { notLinkedReason } from "../common/ui/copy";
import { OFF_SCREEN } from "../common/ui/offScreen";
import { StateChip } from "../common/ui/StateChip";
import { StateGlyph } from "../common/ui/StateGlyph";
import { FILE_MARKER, NOT_LINKED_MARKER } from "../common/ui/stateVocabularyLogic";
import { WorkingChip } from "../common/ui/WorkingChip";
import type { LibraryCardKind } from "../wire";
import { badgeChipFor } from "./badgeChipLogic";
import { useLibraryStatusOn } from "./libraryToggleStore";
import { useCardStatus } from "./useCardStatus";

// The video card mounts the slot bare, so the badge draws the card body's own padding and its
// left edge lines up with the title. The studio and performer tiles already pad the slot.
const BADGE_CLASS: Record<LibraryCardKind, string> = {
  video: "flex items-center gap-1.5 border-t border-border/50 px-2.5 py-1.5",
  studio: "flex items-center gap-1.5",
  performer: "flex items-center gap-1.5",
};

/**
 * A mark whose reason a keyboard or touch reader can reach: it takes focus and is described by the
 * reason, which is also its hover title.
 */
export function ReasonedMark({
  reason,
  children,
}: Readonly<{ reason: string; children: ReactNode }>) {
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
      <span id={reasonId} style={OFF_SCREEN}>
        {reason}
      </span>
    </>
  );
}

function CardStatusBadge({ kind, coveId }: Readonly<{ kind: LibraryCardKind; coveId: number }>) {
  const on = useLibraryStatusOn();
  const { reading, settled, running, pageRefused, source } = useCardStatus(kind, coveId, on);

  const state = reading === null ? null : reading.state;

  const chip = badgeChipFor({ running, settled, state, pageRefused });

  if (chip === null) {
    return null;
  }

  return (
    <div className={BADGE_CLASS[kind]}>
      {chip === "working" ? (
        <WorkingChip />
      ) : chip === "notLinked" ? (
        // Not a state the instance is in: the library carries no ID Whisparr could name this entity
        // by, so the instance was never asked. Drawn rather than left blank, because a card with no
        // badge among cards that have one cannot be told from one still being read.
        <ReasonedMark reason={notLinkedReason(kind, source)}>
          <StatusPill
            variant={NOT_LINKED_MARKER.variant}
            icon={<StateGlyph iconKey={NOT_LINKED_MARKER.iconKey} />}
          >
            {NOT_LINKED_MARKER.label}
          </StatusPill>
        </ReasonedMark>
      ) : state === null ? null : (
        <>
          <StateChip state={state} />
          {reading?.inLibrary === true ? <DownloadedMark /> : null}
        </>
      )}
    </div>
  );
}

// The mark alone, named on hover and to assistive technology: a narrow card has no room for a
// second worded pill in a row the host clips.
function DownloadedMark() {
  return (
    <span
      role="img"
      aria-label={FILE_MARKER.label}
      title={FILE_MARKER.label}
      className="inline-flex"
    >
      <StatusPill variant={FILE_MARKER.variant} icon={<StateGlyph iconKey={FILE_MARKER.iconKey} />}>
        {null}
      </StatusPill>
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
