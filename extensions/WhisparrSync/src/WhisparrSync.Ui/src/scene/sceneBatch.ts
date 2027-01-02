/** The action handler behind the videos selection bar. */
import type { ActionPayload, HandlerResult } from "@cove-extensions/ui-shared";

import { whisparrSyncSceneBatch, type SceneBatchVerb } from "../wire";
import { sceneExcludeConfirmation, VERB_LABEL } from "../common/ui/copy";
import {
  betterFilesConfirmation,
  SCENE_BATCH_DETAIL,
  sceneBatchMonitorConfirmation,
  sceneBatchTitle,
  sceneSearchConfirmation,
  searchLimitReason,
} from "./sceneCopy";
import { runOverSelection, type SelectionRow } from "../common/ui/selectionRun";
import { VERB_GLYPH } from "../common/ui/verbGlyphs";

// Cove sends a video selection singular, and a studio or performer selection plural.
const VIDEOS_SELECTION_TYPE = "video";

// The sync and monitoring first, then the searches, the only rows that download at once, then the rows
// that change what Whisparr accepts in future.
const VERBS = [
  { verb: "sync", startsGroup: false },
  { verb: "monitor", startsGroup: false },
  { verb: "unmonitor", startsGroup: false },
  { verb: "search", startsGroup: true },
  { verb: "searchBetterFiles", startsGroup: false },
  { verb: "exclude", startsGroup: true },
  { verb: "removeExclusion", startsGroup: false },
] as const;

// Unmonitor and removing an exclusion are the undo, so they are not confirmed.
const CONFIRMATION: Partial<Record<SceneBatchVerb, (count: number) => string>> = {
  monitor: sceneBatchMonitorConfirmation,
  search: sceneSearchConfirmation,
  searchBetterFiles: betterFilesConfirmation,
  exclude: sceneExcludeConfirmation,
};

const SEARCHES: ReadonlySet<string> = new Set<SceneBatchVerb>(["search", "searchBetterFiles"]);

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
    searches: SEARCHES.has(verb),
    statesProgress: verb === "sync",
    start: () =>
      whisparrSyncSceneBatch({ body: { entityType, verb, coveIds }, throwOnError: true }),
  }));

  return runOverSelection("video", coveIds, (setup) => {
    if (setup === null || count <= setup.limits.maxSearched) return rows;
    const reason = searchLimitReason(setup.limits.maxSearched);
    return rows.map((row) => (SEARCHES.has(row.key) ? { ...row, detail: reason, reason } : row));
  });
}
