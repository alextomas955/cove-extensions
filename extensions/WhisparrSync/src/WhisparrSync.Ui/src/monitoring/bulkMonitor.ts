/** The action handler behind the studios and performers selection bars. */
import type { ActionPayload, HandlerResult } from "@cove-extensions/ui-shared";

import { whisparrSyncBulkMonitor, type WhisparrEntityKind } from "../wire";
import { counted } from "../common/ui/copy";
import { runOverSelection, type SelectionRow } from "../common/ui/selectionRun";
import { actionsFor, MONITOR_ACTIONS } from "./monitorActionsLogic";
import { MONITOR_ITEM_ICON } from "./MonitorMenuOverlay";

// The host's selection bar normalizes only the two media plurals, so a studio or performer
// selection arrives plural. The read route takes the singular, so the two spellings meet here.
const ENTITY_KIND_BEHIND_SELECTION_TYPE: Record<string, WhisparrEntityKind | undefined> = {
  studios: "studio",
  performers: "performer",
};

export async function monitorSelected(
  _action: unknown,
  { entityType, entityIds }: ActionPayload,
): Promise<HandlerResult> {
  const kind = ENTITY_KIND_BEHIND_SELECTION_TYPE[entityType];
  const count = entityIds.length;
  if (kind === undefined || count === 0) return { cancelled: true };

  // A selection can hold entities in every state, so no one entity's monitored state is read. A
  // studio already monitored is moved to the scope of the row.
  const rows = actionsFor(kind).flatMap((id): SelectionRow[] => {
    const { label, detail, scope, bulk, confirmation, cannotBeUndone } = MONITOR_ACTIONS[id];
    if (bulk === null) return [];
    const { verb, title } = bulk;
    return [
      {
        key: id,
        label,
        detail,
        icon: MONITOR_ITEM_ICON[id],
        title: title(counted(count, kind)),
        confirmation: confirmation?.(count, kind) ?? null,
        destructive: cannotBeUndone,
        isSearch: verb === "searchAllMonitored",
        start: () =>
          whisparrSyncBulkMonitor({
            body: { entityType, verb, scope, entityIds },
            throwOnError: true,
          }),
      },
    ];
  });
  return runOverSelection(kind, entityIds, () => rows);
}
