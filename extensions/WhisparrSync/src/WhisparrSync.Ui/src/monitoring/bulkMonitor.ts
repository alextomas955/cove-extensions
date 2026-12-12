/**
 * The action handler behind the studios and performers selection bars: it asks which monitoring
 * gesture to carry out, then hands the whole selection to one background job.
 *
 * The choice is an imperatively mounted overlay because a bulk handler owns no React tree and a
 * browser confirm answers only yes or no. Leaving without choosing is the cancelled result, so the
 * host issues no request and shows no toast.
 */
import type { ActionPayload, HandlerResult } from "@cove-extensions/ui-shared";

import { announceWhenRunEnds } from "../common/lib/cardsChanged";
import {
  allScenesConfirmation,
  newReleasesConfirmation,
  searchAllMonitoredConfirmation,
} from "../common/ui/copy";
import { whisparrSyncBulkMonitor } from "../wire";
import {
  chooseForSelection,
  chooseOnceSetUp,
  confirmChoice,
  selectionRefusalSentence,
} from "../common/ui/selectionChoice";
import { MONITOR_ITEM_ICON } from "./EntityMonitorMenu";
import {
  bulkMonitorActions,
  type BulkMonitorAction,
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
  const chosen = await chooseOnceSetUp(
    bulkMonitorActions(kind).map((action) => ({ ...action, icon: MONITOR_ITEM_ICON[action.key] })),
    payload.entityIds.length,
  );

  if (chosen === null) {
    return { cancelled: true };
  }

  const confirmation = confirmationFor(chosen, payload.entityIds.length, kind);
  if (confirmation !== null && !(await confirmChoice(chosen.label, confirmation))) {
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
    await chooseForSelection([], payload.entityIds.length, selectionRefusalSentence(refusal));
    return { cancelled: true };
  }

  // Not awaited: the run is the host's job drawer's to report, and the badges are this bundle's to
  // repaint once it has finished. Awaiting it would hold the selection bar for the length of the run.
  // A studio or performer selection repaints the cards of its own kind and nothing else.
  void announceWhenRunEnds(kind, payload.entityIds, jobId);

  return {};
}

// Every row that changes Whisparr in a way the reader cannot take back is confirmed: the wider
// scope asks for a whole back catalogue, the narrower one adds studios and excludes their older
// scenes, and the search downloads. Unmonitor is the undo, so it is not.
function confirmationFor(
  action: BulkMonitorAction,
  selected: number,
  kind: SelectableKind,
): string | null {
  if (action.addsTheBackCatalogue) {
    return allScenesConfirmation(selected, kind);
  }

  if (action.scope === "futureScenes") {
    return newReleasesConfirmation(selected);
  }

  return action.verb === "searchAllMonitored"
    ? searchAllMonitoredConfirmation(selected, kind)
    : null;
}
