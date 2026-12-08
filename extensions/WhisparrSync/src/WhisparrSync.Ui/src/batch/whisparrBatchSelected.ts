/**
 * The action handler behind the videos selection bar: it asks what to do with the selected
 * scenes, then hands the whole selection to one background run.
 *
 * The choice is an imperatively mounted overlay because a selection-bar handler owns no React
 * tree, and a confirm dialog answers yes or no where this needs one of five verbs.
 *
 * Leaving without choosing, and every refusal, answer the cancelled result, which suppresses the
 * host's own toast.
 */
import type { ActionPayload, HandlerResult } from "@cove-extensions/ui-shared";

import { announceWhenRunEnds } from "../common/lib/cardsChanged";
import { ProblemError } from "../common/lib/wireErrors";
import { whisparrSyncSceneBatch } from "../wire";
import {
  batchSearchIsOverTheBoundSentence,
  bulkSelectionIsOverTheBoundSentence,
  MENU_ADD,
  MENU_EXCLUDE,
  MENU_MONITOR,
  MENU_UNMONITOR,
  RUN_WAS_NOT_STARTED,
  SCENE_SEARCH,
} from "../common/ui/copy";
import { chooseForSelection } from "../common/ui/selectionChoice";
import { VERB_GLYPH } from "../common/ui/verbGlyphs";

// The host's selection bar normalizes only the two media plurals, so a studio or performer
// selection arrives plural while a video selection arrives singular. The route names the same
// singular.
const VIDEOS_SELECTION_TYPE = "video";

// The order is the invariant: safest first, the only row that can download fourth, and the row that
// changes what Whisparr accepts in future last.
const ROWS = (
  [
    { label: MENU_ADD, verb: "add" },
    { label: MENU_MONITOR, verb: "monitor" },
    { label: MENU_UNMONITOR, verb: "unmonitor" },
    { label: SCENE_SEARCH, verb: "search" },
    { label: MENU_EXCLUDE, verb: "exclude" },
  ] as const
).map((row) => ({ ...row, key: row.verb, icon: VERB_GLYPH[row.verb] }));

export async function sceneBatchSelected(
  _action: unknown,
  payload: ActionPayload,
): Promise<HandlerResult> {
  if (payload.entityType !== VIDEOS_SELECTION_TYPE || payload.entityIds.length === 0) {
    return { cancelled: true };
  }

  const chosen = await chooseForSelection(ROWS, payload.entityIds.length, null);

  if (chosen === null) {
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
    await chooseForSelection([], payload.entityIds.length, refusalSentenceFor(refusal));
    return { cancelled: true };
  }

  // Not awaited: the run is the host's job drawer's to report, and the badges under the selection
  // bar are this bundle's to repaint once it has finished.
  void announceWhenRunEnds("video", payload.entityIds, jobId);

  return {};
}

// Chosen on the code the answer names, never on its text: a refusal body can carry a full stack
// trace. The bound is the one the route refused above, so the sentence cannot name a limit the
// server does not hold. A refusal naming no bound falls through: a number invented here would read
// as the server's.
function refusalSentenceFor(refusal: unknown): string {
  if (!(refusal instanceof ProblemError) || refusal.max === null) return RUN_WAS_NOT_STARTED;

  switch (refusal.code) {
    case "TOO_MANY_IDS":
      return bulkSelectionIsOverTheBoundSentence(refusal.max);
    case "TOO_MANY_SEARCH_IDS":
      return batchSearchIsOverTheBoundSentence(refusal.max);
    default:
      return RUN_WAS_NOT_STARTED;
  }
}
