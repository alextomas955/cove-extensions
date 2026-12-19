/**
 * The action handler behind the videos selection bar: it asks what to do with the selected
 * scenes, then hands the whole selection to one background run.
 *
 * The choice is an imperatively mounted overlay because a selection-bar handler owns no React
 * tree, and a confirm dialog answers yes or no where this needs one of six verbs.
 *
 * Leaving without choosing, and every refusal, answer the cancelled result, which suppresses the
 * host's own toast.
 */
import type { ActionPayload, HandlerResult } from "@cove-extensions/ui-shared";

import { reportWhenRunEnds } from "../common/lib/runReport";
import { whisparrSyncSceneBatch, type SceneBatchVerb } from "../wire";
import {
  BULK_ADD_DETAIL,
  BULK_MONITOR_DETAIL,
  sceneExcludeConfirmation,
  sceneMonitorConfirmation,
  sceneSearchConfirmation,
  VERB_LABEL,
} from "../common/ui/copy";
import {
  chooseForSelection,
  chooseOnceSetUp,
  confirmChoice,
  selectionRefusalSentence,
} from "../common/ui/selectionChoice";
import { VERB_GLYPH } from "../common/ui/verbGlyphs";

// The host's selection bar normalizes only the two media plurals, so a studio or performer
// selection arrives plural while a video selection arrives singular. The route names the same
// singular.
const VIDEOS_SELECTION_TYPE = "video";

// The order is the invariant, in three groups: adding and monitoring, then the search, the only row
// that downloads at once, then the two rows that change what Whisparr accepts in future, the undo
// after the verb it undoes.
const ROWS = (
  [
    { verb: "add", detail: BULK_ADD_DETAIL, startsGroup: false },
    { verb: "monitor", detail: BULK_MONITOR_DETAIL, startsGroup: false },
    { verb: "unmonitor", detail: null, startsGroup: false },
    { verb: "search", detail: null, startsGroup: true },
    { verb: "exclude", detail: null, startsGroup: true },
    { verb: "removeExclusion", detail: null, startsGroup: false },
  ] as const
).map((row) => ({
  ...row,
  key: row.verb,
  label: VERB_LABEL[row.verb],
  icon: VERB_GLYPH[row.verb],
}));

// Monitor and search download, and an exclusion changes what Whisparr accepts, so all three are
// confirmed. Only the two that download paint the confirm button red. Unmonitor and removing an
// exclusion are the undo, so they are not confirmed.
const CONFIRMATION: Partial<
  Record<SceneBatchVerb, { message: (count: number) => string; destructive: boolean }>
> = {
  monitor: { message: sceneMonitorConfirmation, destructive: true },
  search: { message: sceneSearchConfirmation, destructive: true },
  exclude: { message: sceneExcludeConfirmation, destructive: false },
};

export async function sceneBatchSelected(
  _action: unknown,
  payload: ActionPayload,
): Promise<HandlerResult> {
  if (payload.entityType !== VIDEOS_SELECTION_TYPE || payload.entityIds.length === 0) {
    return { cancelled: true };
  }

  const chosen = await chooseOnceSetUp(ROWS, payload.entityIds.length);

  if (chosen === null) {
    return { cancelled: true };
  }

  const confirmation = CONFIRMATION[chosen.verb];
  if (
    confirmation !== undefined &&
    !(await confirmChoice(
      chosen.label,
      confirmation.message(payload.entityIds.length),
      confirmation.destructive,
    ))
  ) {
    return { cancelled: true };
  }

  let jobId: string;
  try {
    ({
      data: { jobId },
    } = await whisparrSyncSceneBatch({
      body: { entityType: payload.entityType, verb: chosen.verb, coveIds: payload.entityIds },
      throwOnError: true,
    }));
  } catch (refusal) {
    // Nothing is rethrown. A HandlerResult carries no error member, so anything escaping here
    // reaches the host's own alert, which shows the answer's raw text. The refusal is stated in the
    // same overlay, where the choice was made.
    await chooseForSelection(
      [],
      payload.entityIds.length,
      selectionRefusalSentence(refusal),
      "error",
    );
    return { cancelled: true };
  }

  // Not awaited: awaiting it would hold the selection bar for the length of the run.
  void reportWhenRunEnds("video", payload.entityIds, jobId);

  return {};
}
