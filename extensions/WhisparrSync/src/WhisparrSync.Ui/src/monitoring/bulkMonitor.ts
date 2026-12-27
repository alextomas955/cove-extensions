/** The action handler behind the studios and performers selection bars. */
import type { ActionPayload, HandlerResult } from "@cove-extensions/ui-shared";

import { whisparrSyncBulkMonitor, type WhisparrEntityKind } from "../wire";
import { runOverSelection, type SelectionRow } from "../common/ui/selectionRun";
import { cannotBeUndone, monitorConfirmation } from "./monitorMenuLogic";
import { bulkMonitorActions, selectionTitle } from "./bulkMonitorLogic";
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

  const rows = bulkMonitorActions(kind).map(
    ({ key, label, detail, verb, scope, row }): SelectionRow => ({
      key,
      label,
      detail,
      icon: MONITOR_ITEM_ICON[key],
      title: selectionTitle(row, count, kind),
      confirmation: monitorConfirmation(row, count, kind),
      destructive: cannotBeUndone(row),
      isSearch: verb === "searchAllMonitored",
      start: () =>
        whisparrSyncBulkMonitor({
          body: { entityType, verb, scope, entityIds },
          throwOnError: true,
        }),
    }),
  );
  return runOverSelection(kind, entityIds, () => rows);
}
