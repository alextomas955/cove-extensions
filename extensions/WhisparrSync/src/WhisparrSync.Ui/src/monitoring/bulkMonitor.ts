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
import { noticeTextOf } from "../common/ui/Notice";
import {
  chooseOnceSetUp,
  confirmChoice,
  readCoveLinks,
  selectionRefusalSentence,
  stateOverSelection,
} from "../common/ui/selectionChoice";
import { MONITOR_ITEM_ICON } from "./EntityMonitorButton";
import {
  bulkMonitorActions,
  cannotBeUndone,
  monitorConfirmation,
  selectionTitle,
  type SelectableKind,
} from "./monitorMenuLogic";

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
  const count = payload.entityIds.length;
  const rows = bulkMonitorActions(kind).map((action) => ({
    ...action,
    icon: MONITOR_ITEM_ICON[action.key],
  }));
  const coveLinks = readCoveLinks();
  const chosen = await chooseOnceSetUp({ rows: () => rows, count, kind, coveLinks });

  if (chosen === null) {
    return { cancelled: true };
  }

  const { label, row } = chosen;
  const title = selectionTitle(row, count, kind);
  const message = monitorConfirmation(row, count, kind);
  if (
    message !== null &&
    !(await confirmChoice({ label, title, message, destructive: cannotBeUndone(row) }))
  ) {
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
  } catch (error) {
    // Nothing is rethrown. A HandlerResult carries no error member, so anything escaping here
    // reaches the host's own alert, which shows the answer's raw text. The refusal is stated in the
    // same overlay the offer path reaches when it has nothing to offer.
    await stateOverSelection(
      count,
      "problem",
      noticeTextOf(selectionRefusalSentence(error)),
      coveLinks,
    );
    return { cancelled: true };
  }

  // Not awaited: awaiting it would hold the selection bar for the length of the run.
  void reportWhenRunEnds(
    title,
    kind,
    payload.entityIds,
    jobId,
    chosen.verb === "searchAllMonitored",
    coveLinks,
  );

  return {};
}
