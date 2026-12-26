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
  SCENE_BATCH_DETAIL,
  sceneBatchMonitorConfirmation,
  sceneBatchTitle,
  sceneExcludeConfirmation,
  sceneSearchConfirmation,
  searchLimitReason,
  VERB_LABEL,
} from "../common/ui/copy";
import { noticeTextOf } from "../common/ui/Notice";
import {
  chooseOnceSetUp,
  confirmChoice,
  readCoveLinks,
  selectionRefusalSentence,
  stateOverSelection,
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
    { verb: "add", startsGroup: false },
    { verb: "monitor", startsGroup: false },
    { verb: "unmonitor", startsGroup: false },
    { verb: "search", startsGroup: true },
    { verb: "exclude", startsGroup: true },
    { verb: "removeExclusion", startsGroup: false },
  ] as const
).map((row) => ({
  ...row,
  key: row.verb,
  detail: SCENE_BATCH_DETAIL[row.verb],
  label: VERB_LABEL[row.verb],
  icon: VERB_GLYPH[row.verb],
}));

// The search stays in its place over a selection larger than one search may hold, and says so.
function rowsOver(count: number, maxSearched: number | null) {
  if (maxSearched === null || count <= maxSearched) return ROWS;
  const reason = searchLimitReason(maxSearched);
  return ROWS.map((row) => (row.verb === "search" ? { ...row, detail: reason, reason } : row));
}

// Monitor and search download, and an exclusion changes what Whisparr accepts, so all three are
// confirmed. Unmonitor and removing an exclusion are the undo, so they are not confirmed.
const CONFIRMATION: Partial<Record<SceneBatchVerb, (count: number) => string>> = {
  monitor: sceneBatchMonitorConfirmation,
  search: sceneSearchConfirmation,
  exclude: sceneExcludeConfirmation,
};

export async function sceneBatchSelected(
  _action: unknown,
  payload: ActionPayload,
): Promise<HandlerResult> {
  if (payload.entityType !== VIDEOS_SELECTION_TYPE || payload.entityIds.length === 0) {
    return { cancelled: true };
  }

  const count = payload.entityIds.length;
  const coveLinks = readCoveLinks();
  const chosen = await chooseOnceSetUp({
    rows: (maxSearched) => rowsOver(count, maxSearched),
    count,
    kind: "video",
    coveLinks,
  });

  if (chosen === null) {
    return { cancelled: true };
  }

  const title = sceneBatchTitle(chosen.verb, count);
  const message = CONFIRMATION[chosen.verb]?.(count);
  if (
    message !== undefined &&
    !(await confirmChoice({ label: chosen.label, title, message, destructive: false }))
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
  } catch (error) {
    // Nothing is rethrown. A HandlerResult carries no error member, so anything escaping here
    // reaches the host's own alert, which shows the answer's raw text. The refusal is stated in the
    // same overlay, where the choice was made.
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
    "video",
    payload.entityIds,
    jobId,
    chosen.verb === "search",
    coveLinks,
  );

  return {};
}
