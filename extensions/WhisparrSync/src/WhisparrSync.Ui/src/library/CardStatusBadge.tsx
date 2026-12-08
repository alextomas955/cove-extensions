/**
 * The Whisparr status on one library card, for all three card kinds.
 *
 * The host clips this box, so the badge is one row and never wraps. A card with no reading draws
 * nothing; the reason is stated once for the page on the toolbar control.
 */
import { StateChip } from "../common/ui/StateChip";
import { WorkingChip } from "../common/ui/WorkingChip";
import { deriveState, type WhisparrEntityState } from "../common/ui/stateVocabularyLogic";
import type { LibraryCardKind } from "../wire";
import { badgeChipFor } from "./badgeChipLogic";
import { NotLinkedChip } from "./NotLinkedChip";
import { useLibraryStatusOn } from "./libraryToggleStore";
import { useCardStatus } from "./useCardStatus";

export function CardStatusBadge({
  kind,
  coveId,
}: Readonly<{ kind: LibraryCardKind; coveId: number }>) {
  const on = useLibraryStatusOn();
  const { reading, settled, running, pageRefused, source } = useCardStatus(kind, coveId, on);

  const state: WhisparrEntityState | null = reading === null ? null : deriveState(reading);

  const chip = badgeChipFor({ running, settled, state, pageRefused });

  if (chip === null) {
    return null;
  }

  return (
    // The padding is the card body's own, so the badge's left edge lines up with the title above it.
    <div className="flex items-center gap-1.5 border-t border-border/50 px-2.5 py-1.5">
      {chip === "working" ? (
        <WorkingChip />
      ) : chip === "notLinked" ? (
        <NotLinkedChip kind={kind} source={source} />
      ) : state === null ? null : (
        <StateChip state={state} />
      )}
    </div>
  );
}
