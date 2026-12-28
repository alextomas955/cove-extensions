import { type Dispatch } from "react";
import { useMutation, useQueryClient } from "@tanstack/react-query";

import {
  whisparrSyncMonitorAllMissing,
  whisparrSyncMonitorMissingSelection,
  whisparrSyncUnmonitorAllMissing,
  type WhisparrEntityKind,
} from "../wire";
import { OWN_FEEDBACK } from "../common/lib/ownFeedback";
import { keptRuns } from "../common/lib/keptRuns";
import { failedPressOf } from "../common/lib/pressLogic";
import type { Run } from "../common/lib/run";
import { useRereadSetupOnRefusal } from "../common/lib/useSetup";
import type { MissingEvent } from "./missingPressLogic";
import type { MarkAllVerb, MissingRun, RunPress } from "./missingRunLogic";
import { narrowingQuery } from "./missingUrlLogic";
import { useMarkPagesStale } from "./useMissingPage";

const MARK_ALL_VERBS = {
  monitor: whisparrSyncMonitorAllMissing,
  unmonitor: whisparrSyncUnmonitorAllMissing,
} satisfies Record<MarkAllVerb, unknown>;

// A run over the whole list sends the search and the filters, and the server works out the scenes.
async function start(path: { kind: WhisparrEntityKind; coveId: number }, run: MissingRun) {
  const { data } =
    run.kind === "scenes"
      ? await whisparrSyncMonitorMissingSelection({
          path,
          body: { providerSceneIds: [...run.providerSceneIds], verb: run.verb },
          throwOnError: true,
        })
      : await MARK_ALL_VERBS[run.verb]({
          path,
          query: narrowingQuery(run.narrowing),
          throwOnError: true,
        });
  return data;
}

export const missingRuns = keptRuns<RunPress>("missing");

/** @returns the job that press started, or null where it started none, and what starts the next */
export function useMissingRun(
  kind: WhisparrEntityKind,
  coveId: number,
  press: RunPress,
  dispatch: Dispatch<MissingEvent>,
): { readonly run: Run | null; readonly send: (run: MissingRun) => void } {
  const queryClient = useQueryClient();
  const markPagesStale = useMarkPagesStale(kind, coveId);
  const rereadSetup = useRereadSetupOnRefusal();

  const { mutate } = useMutation({
    mutationFn: (run: MissingRun) => start({ kind, coveId }, run),
    meta: OWN_FEEDBACK,
    onMutate: (run) => dispatch({ type: "runPress", press: { kind: "inFlight", sent: run } }),
    onSuccess: (answer, run) => {
      const press: RunPress = { kind: "answered", sent: run, answer };
      dispatch({ type: "runPress", press });
      missingRuns.started(queryClient, [kind, coveId], press, () => {
        if (run.verb === "search") dispatch({ type: "searchSent", at: Date.now() });
        markPagesStale();
      });
    },
    onError: (error, run) => {
      void rereadSetup(error);
      dispatch({ type: "runPress", press: failedPressOf(run, error) });
    },
  });

  return { run: missingRuns.useRun([kind, coveId], press).run, send: mutate };
}
