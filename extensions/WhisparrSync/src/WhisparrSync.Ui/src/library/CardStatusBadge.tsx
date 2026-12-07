/**
 * The Whisparr status on one library card, for all three card kinds.
 *
 * The host clips this box, so the badge is one row and never wraps. A card with no reading draws
 * nothing; the reason is stated once for the page on the toolbar control.
 */
import { StateChip } from "../common/ui/StateChip";
import { NotLinkedChip } from "../common/ui/NotLinkedChip";
import { WorkingChip } from "../common/ui/WorkingChip";
import { deriveState, type WhisparrEntityState } from "../common/ui/stateVocabularyLogic";
import type { LibraryCardKind } from "../wire";
import { badgeChipFor } from "./badgeChipLogic";
import { BADGE_STRIP_CLASS } from "./libraryClasses";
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
    <div className={BADGE_STRIP_CLASS}>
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
