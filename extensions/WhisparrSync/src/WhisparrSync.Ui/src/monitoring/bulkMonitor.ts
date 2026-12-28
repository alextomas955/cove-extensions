/** The action handler behind the studios and performers selection bars. */
import type { ActionPayload, HandlerResult } from "@cove-extensions/ui-shared";

import { whisparrSyncBulkMonitor, type WhisparrEntityKind } from "../wire";
import { counted, sourceName } from "../common/ui/copy";
import { runOverSelection, type SelectionRow } from "../common/ui/selectionRun";
import { ALL_ACTIONS, MONITOR_ACTIONS } from "./monitorActionsLogic";
import { MONITOR_ITEM_ICON } from "./MonitorMenuOverlay";

// Cove's selection bar makes only its two media plurals singular, so these two arrive plural.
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

  // A selection can hold entities in every state, so no monitored state is read.
  return runOverSelection(kind, entityIds, (setup) =>
    ALL_ACTIONS.flatMap((id): SelectionRow[] => {
      const { label, detail, scope, bulk, confirmation, cannotBeUndoneFor } = MONITOR_ACTIONS[id];
      if (bulk === null) return [];
      const { verb, title } = bulk;
      return [
        {
          key: id,
          label,
          detail: detail(kind),
          icon: MONITOR_ITEM_ICON[id],
          title: title(counted(count, kind)),
          confirmation: confirmation?.(count, kind, sourceName(setup?.source ?? null)) ?? null,
          destructive: cannotBeUndoneFor === kind,
          isSearch: verb === "searchAllMonitored",
          start: () =>
            whisparrSyncBulkMonitor({
              body: { entityType, verb, scope, entityIds },
              throwOnError: true,
            }),
        },
      ];
    }),
  );
}
