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

import { announceWhenRunEnds } from "../common/lib/cardsChanged";
import { whisparrSyncSceneBatch } from "../wire";
import {
  MENU_ADD,
  MENU_EXCLUDE,
  MENU_MONITOR,
  MENU_REMOVE_EXCLUSION,
  MENU_UNMONITOR,
  SCENE_SEARCH,
  sceneExcludeConfirmation,
  sceneSearchConfirmation,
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

// The order is the invariant: safest first, the only row that can download fourth, and the two rows
// that change what Whisparr accepts in future last, the undo after the verb it undoes.
const ROWS = (
  [
    { label: MENU_ADD, verb: "add" },
    { label: MENU_MONITOR, verb: "monitor" },
    { label: MENU_UNMONITOR, verb: "unmonitor" },
    { label: SCENE_SEARCH, verb: "search" },
    { label: MENU_EXCLUDE, verb: "exclude" },
    { label: MENU_REMOVE_EXCLUSION, verb: "removeExclusion" },
  ] as const
).map((row) => ({ ...row, key: row.verb, icon: VERB_GLYPH[row.verb] }));

// Search downloads and an exclusion changes what Whisparr accepts, so both are confirmed. Removing
// an exclusion is the undo, so it is not.
const CONFIRMATION: Partial<Record<(typeof ROWS)[number]["verb"], (count: number) => string>> = {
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

  const chosen = await chooseOnceSetUp(ROWS, payload.entityIds.length);

  if (chosen === null) {
    return { cancelled: true };
  }

  const confirmation = CONFIRMATION[chosen.verb]?.(payload.entityIds.length);
  if (confirmation !== undefined && !(await confirmChoice(chosen.label, confirmation))) {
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
    await chooseForSelection([], payload.entityIds.length, selectionRefusalSentence(refusal));
    return { cancelled: true };
  }

  // Not awaited: the run is the host's job drawer's to report, and the badges under the selection
  // bar are this bundle's to repaint once it has finished.
  void announceWhenRunEnds("video", payload.entityIds, jobId);

  return {};
}
