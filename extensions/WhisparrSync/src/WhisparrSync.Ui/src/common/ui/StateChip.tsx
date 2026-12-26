/**
 * One entity state, rendered as the shared `StatusPill` with the vocabulary's glyph in its `icon`
 * slot, so a status never rides on colour alone.
 */
import { StatusPill } from "@cove-extensions/ui-shared";

import { StateGlyph } from "./StateGlyph";
import type { WhisparrEntityState } from "../../wire";
import { NOT_LINKED_MARKER, STATE_VOCABULARY, type StateDescription } from "./stateVocabularyLogic";

export function StateChip({ state }: Readonly<{ state: WhisparrEntityState }>) {
  return <DescribedChip description={STATE_VOCABULARY[state]} />;
}

/** Cove holds no ID Whisparr could name the entity by, so Whisparr was never asked for a state. */
export function NotLinkedChip() {
  return <DescribedChip description={NOT_LINKED_MARKER} />;
}

function DescribedChip({ description }: Readonly<{ description: StateDescription }>) {
  return (
    <StatusPill variant={description.variant} icon={<StateGlyph iconKey={description.iconKey} />}>
      {description.label}
    </StatusPill>
  );
}
