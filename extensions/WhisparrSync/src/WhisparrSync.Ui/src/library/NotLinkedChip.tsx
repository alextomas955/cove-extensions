/**
 * What a surface draws for an entity the library holds no usable link for.
 *
 * Not a state the instance is in: Whisparr names entities in one source's
 * namespace, the library carries no identifier in it for this one, and so the instance was never
 * asked. Drawn rather than left blank, because a card with no badge among cards that have one
 * reads as an oversight and cannot be told from one still being read.
 *
 * Drawn as the same `StatusPill` a state is, so a reader meets one badge family rather than two.
 */
import { StatusPill } from "@cove-extensions/ui-shared";

import { notLinkedReason } from "../common/ui/copy";
import { StateGlyph } from "../common/ui/StateGlyph";
import { NOT_LINKED_MARKER } from "../common/ui/stateVocabularyLogic";
import type { LibraryCardKind, MetadataSource } from "../wire";

export function NotLinkedChip({
  kind,
  source,
}: Readonly<{ kind: LibraryCardKind; source: MetadataSource | null }>) {
  return (
    <StatusPill
      variant={NOT_LINKED_MARKER.variant}
      title={notLinkedReason(kind, source)}
      icon={<StateGlyph iconKey={NOT_LINKED_MARKER.iconKey} />}
    >
      {NOT_LINKED_MARKER.label}
    </StatusPill>
  );
}
