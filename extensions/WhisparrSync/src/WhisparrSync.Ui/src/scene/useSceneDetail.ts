import { useCallback } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import {
  whisparrSyncAddScene,
  whisparrSyncExcludeScene,
  whisparrSyncGetSceneDetailOptions,
  whisparrSyncGetSceneDetailQueryKey,
  whisparrSyncLinkSceneFile,
  whisparrSyncMonitorScene,
  whisparrSyncRemoveSceneExclusion,
  whisparrSyncSearchScene,
  whisparrSyncUnmonitorScene,
  type SceneBatchVerb,
  type SceneDetailView,
} from "../wire";
import { announceCardsChanged } from "../common/lib/cardsChanged";
import { keptRuns } from "../common/lib/keptRuns";
import { OWN_FEEDBACK } from "../common/lib/ownFeedback";
import { pressOf } from "../common/lib/pressLogic";
import type { Run } from "../common/lib/run";
import { useRereadSetupOnRefusal, useSetupReadAgain } from "../common/lib/useSetup";
import { isPermissionRefusal, retryUnlessRefused } from "../common/lib/wireErrors";
import { asyncReadOf, type AsyncRead } from "../common/ui/asyncRegionLogic";
import type { LinkFilePress, ScenePress } from "./scenePressLogic";

export interface SceneDetail {
  readonly read: AsyncRead;
  /** A new read would be refused again. */
  readonly readRefused: boolean;
  readonly view: SceneDetailView | null;
  readonly press: ScenePress;
  /** The last verb came after the last Link my file press and after what that press started. */
  readonly verbIsLatest: boolean;
  readonly act: (verb: SceneBatchVerb) => void;
  readonly readAgain: () => void;
  readonly linkPress: LinkFilePress;
  readonly linkRun: Run | null;
  /** Gives Whisparr the file Cove has for this scene. */
  readonly linkFile: () => void;
}

const SCENE_VERBS = {
  add: whisparrSyncAddScene,
  monitor: whisparrSyncMonitorScene,
  unmonitor: whisparrSyncUnmonitorScene,
  search: whisparrSyncSearchScene,
  exclude: whisparrSyncExcludeScene,
  removeExclusion: whisparrSyncRemoveSceneExclusion,
} satisfies Record<SceneBatchVerb, unknown>;

const FILE_IMPORT_REREAD_MS = 2_000;

// After this the warning stays until the tab is opened again, so an import Whisparr refused does
// not keep the tab asking.
const FILE_IMPORT_WAIT_MS = 120_000;

const linkRuns = keptRuns<LinkFilePress>("sceneLink");

export function useSceneDetail(coveId: number): SceneDetail {
  const queryClient = useQueryClient();
  const rereadSetup = useRereadSetupOnRefusal();

  const markStale = useCallback(() => {
    void queryClient.invalidateQueries({
      queryKey: whisparrSyncGetSceneDetailQueryKey({ path: { coveId } }),
    });
    // The badges on Cove's cards are not in the query cache.
    announceCardsChanged("video", [coveId]);
  }, [queryClient, coveId]);

  const mutation = useMutation({
    mutationFn: async (verb: SceneBatchVerb) =>
      (await SCENE_VERBS[verb]({ path: { coveId }, throwOnError: true })).data,
    meta: OWN_FEEDBACK,
    // After a failure too: Exclude can unmonitor the scene and then get no answer. Not awaited, so
    // the controls are released when the verb is answered.
    onSettled: markStale,
    onError: (error) => {
      void rereadSetup(error);
    },
  });

  const link = useMutation({
    mutationFn: async () =>
      (await whisparrSyncLinkSceneFile({ path: { coveId }, throwOnError: true })).data,
    meta: OWN_FEEDBACK,
    // The run is followed here because the user can leave the video before it ends.
    onSuccess: (answer) => {
      const press: LinkFilePress = { kind: "answered", sent: undefined, answer };
      linkRuns.started(queryClient, [coveId], press, markStale);
    },
    onError: (error) => {
      void rereadSetup(error);
    },
  });
  const linkPress = linkRuns.usePress([coveId], pressOf(link));
  const { run: linkRun, endedAt: linkEndedAt } = linkRuns.useRun([coveId], linkPress);

  const query = useQuery({
    ...whisparrSyncGetSceneDetailOptions({ path: { coveId } }),
    retry: retryUnlessRefused,
    // The run queues a ManualImport command in Whisparr and ends without waiting for it, so a read
    // made as the run ends can still find no file.
    refetchInterval: (read) =>
      linkEndedAt !== null &&
      (read.state.data?.coveFileNotInWhisparr === true ||
        read.state.data?.refusal === "didNotReachWhisparr") &&
      Date.now() + FILE_IMPORT_REREAD_MS <= linkEndedAt + FILE_IMPORT_WAIT_MS
        ? FILE_IMPORT_REREAD_MS
        : false,
  });

  const setupAgain = useSetupReadAgain();

  return {
    read: { ...asyncReadOf(query), reading: query.isFetching || setupAgain.pending },
    readRefused: isPermissionRefusal(query.error),
    view: query.data ?? null,
    press: pressOf(mutation),
    verbIsLatest: mutation.submittedAt > Math.max(link.submittedAt, linkEndedAt ?? 0),
    act: (verb) => {
      mutation.mutate(verb);
    },
    readAgain: () => {
      setupAgain.readAgain(() => void query.refetch());
    },
    linkPress,
    linkRun,
    linkFile: () => {
      link.mutate();
    },
  };
}
