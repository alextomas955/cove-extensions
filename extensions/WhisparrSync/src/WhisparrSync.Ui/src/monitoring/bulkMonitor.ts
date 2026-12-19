/**
 * The action handler behind the studios and performers selection bars: it asks which monitoring
 * gesture to carry out, then hands the whole selection to one background job.
 *
 * The choice is an imperatively mounted overlay because a bulk handler owns no React tree and a
 * browser confirm answers only yes or no. Leaving without choosing is the cancelled result, so the
 * host issues no request and shows no toast.
 */
import type { ActionPayload, HandlerResult } from "@cove-extensions/ui-shared";

import { reportWhenRunEnds } from "../common/lib/runReport";
import { whisparrSyncBulkMonitor } from "../wire";
import {
  chooseForSelection,
  chooseOnceSetUp,
  confirmChoice,
  selectionRefusalSentence,
} from "../common/ui/selectionChoice";
import { MONITOR_ITEM_ICON } from "./EntityMonitorButton";
import { bulkMonitorActions, monitorConfirmation, type SelectableKind } from "./monitorMenuLogic";

// The host's selection bar normalizes only the two media plurals, so a studio or performer
// selection arrives plural. The read route takes the singular, so the two spellings meet here.
const ENTITY_KIND_BEHIND_SELECTION_TYPE: Record<string, SelectableKind | undefined> = {
  studios: "studio",
  performers: "performer",
};

export async function monitorSelected(
  _action: unknown,
  payload: ActionPayload,
): Promise<HandlerResult> {
  const kind = ENTITY_KIND_BEHIND_SELECTION_TYPE[payload.entityType];
  if (kind === undefined || payload.entityIds.length === 0) {
    return { cancelled: true };
  }

  // The setup is read rather than any entity in the selection.
  const chosen = await chooseOnceSetUp(
    bulkMonitorActions(kind).map((action) => ({ ...action, icon: MONITOR_ITEM_ICON[action.key] })),
    payload.entityIds.length,
  );

  if (chosen === null) {
    return { cancelled: true };
  }

  // Every confirmed row starts downloads or cannot be undone from Cove.
  const confirmation = monitorConfirmation(chosen.row, payload.entityIds.length, kind);
  if (confirmation !== null && !(await confirmChoice(chosen.label, confirmation, true))) {
    return { cancelled: true };
  }

  let jobId: string;
  try {
    ({
      data: { jobId },
    } = await whisparrSyncBulkMonitor({
      body: {
        entityType: payload.entityType,
        verb: chosen.verb,
        scope: chosen.scope,
        entityIds: payload.entityIds,
      },
      throwOnError: true,
    }));
  } catch (refusal) {
    // Nothing is rethrown. A HandlerResult carries no error member, so anything escaping here
    // reaches the host's own alert, which shows the answer's raw text. The refusal is stated in the
    // same overlay the offer path reaches when it has nothing to offer.
    await chooseForSelection(
      [],
      payload.entityIds.length,
      selectionRefusalSentence(refusal),
      "error",
    );
    return { cancelled: true };
  }

  // Not awaited: awaiting it would hold the selection bar for the length of the run.
  void reportWhenRunEnds(kind, payload.entityIds, jobId);

  return {};
}
