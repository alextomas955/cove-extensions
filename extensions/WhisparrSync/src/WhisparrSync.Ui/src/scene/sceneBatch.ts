/** The action handler behind the videos selection bar, which offers the six scene verbs. */
import type { ActionPayload, HandlerResult } from "@cove-extensions/ui-shared";

import { whisparrSyncSceneBatch, type SceneBatchVerb } from "../wire";
import { VERB_LABEL } from "../common/ui/copy";
import {
  SCENE_BATCH_DETAIL,
  sceneBatchMonitorConfirmation,
  sceneBatchTitle,
  sceneExcludeConfirmation,
  sceneSearchConfirmation,
  searchLimitReason,
} from "./sceneCopy";
import { runOverSelection, type SelectionRow } from "../common/ui/selectionRun";
import { VERB_GLYPH } from "../common/ui/verbGlyphs";

// The host's selection bar normalizes only the two media plurals, so a studio or performer
// selection arrives plural while a video selection arrives singular. The route names the same
// singular.
const VIDEOS_SELECTION_TYPE = "video";

// The order is the invariant, in three groups: adding and monitoring, then the search, the only row
// that downloads at once, then the two rows that change what Whisparr accepts in future, the undo
// after the verb it undoes.
const VERBS = [
  { verb: "add", startsGroup: false },
  { verb: "monitor", startsGroup: false },
  { verb: "unmonitor", startsGroup: false },
  { verb: "search", startsGroup: true },
  { verb: "exclude", startsGroup: true },
  { verb: "removeExclusion", startsGroup: false },
] as const;

// Monitor and search download, and an exclusion changes what Whisparr accepts, so all three are
// confirmed. Unmonitor and removing an exclusion are the undo, so they are not confirmed.
const CONFIRMATION: Partial<Record<SceneBatchVerb, (count: number) => string>> = {
  monitor: sceneBatchMonitorConfirmation,
  search: sceneSearchConfirmation,
  exclude: sceneExcludeConfirmation,
};

export async function sceneBatchSelected(
  _action: unknown,
  { entityType, entityIds: coveIds }: ActionPayload,
): Promise<HandlerResult> {
  const count = coveIds.length;
  if (entityType !== VIDEOS_SELECTION_TYPE || count === 0) return { cancelled: true };

  const rows = VERBS.map(({ verb, startsGroup }): SelectionRow => ({
    key: verb,
    label: VERB_LABEL[verb],
    icon: VERB_GLYPH[verb],
    detail: SCENE_BATCH_DETAIL[verb],
    startsGroup,
    title: sceneBatchTitle(verb, count),
    confirmation: CONFIRMATION[verb]?.(count) ?? null,
    destructive: false,
    isSearch: verb === "search",
    start: () =>
      whisparrSyncSceneBatch({ body: { entityType, verb, coveIds }, throwOnError: true }),
  }));

  // The search stays in its place over a selection larger than one search may hold, and says so.
  return runOverSelection("video", coveIds, (maxSearched) => {
    if (maxSearched === null || count <= maxSearched) return rows;
    const reason = searchLimitReason(maxSearched);
    return rows.map((row) => (row.isSearch ? { ...row, detail: reason, reason } : row));
  });
}
