/**
 * Cove's `EntityReferenceValue` keeps the text "Loading" for an id that no entity has, so a rule
 * for a deleted studio would look stuck.
 *
 * The server says which ids are gone, because a failed lookup here can also mean that the user may
 * not read the entity, or that the request was lost.
 */
import { EntityReferenceValue } from "@cove/runtime/components";

import type { EntityReferenceType } from "@cove/runtime/components";

export function RuleKeyLabel({
  entityType,
  id,
  orphaned,
}: Readonly<{
  entityType: EntityReferenceType;
  id: number;
  orphaned: boolean;
}>) {
  if (!orphaned) {
    return <EntityReferenceValue entityType={entityType} value={id} />;
  }

  // The id is all the user has left to recognise the rule by.
  return (
    <span className="text-muted-foreground">
      Deleted {entityType} (was #{id}). This rule no longer applies.
    </span>
  );
}
