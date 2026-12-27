/** One scene's data layer: the only place that reads what Whisparr holds for a video. */
import { useCallback, useState } from "react";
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
import { followedRun, type Run } from "../common/lib/run";
import { followRunOptions, whenFollowedRunEnds } from "../common/lib/runCompletion";
import { useRereadSetupOnRefusal, useSetupReadAgain } from "../common/lib/useSetup";
import { isPermissionRefusal, retryUnlessRefused } from "../common/lib/wireErrors";
import { asyncReadOf, type AsyncRead } from "../common/ui/asyncRegionLogic";
import type { LinkFilePress, ScenePress } from "./scenePressLogic";

export interface SceneDetail {
  readonly read: AsyncRead;
  /** The last read failed because Cove refused the caller, which a new read would meet again. */
  readonly readRefused: boolean;
  /** Null before any read has answered. */
  readonly view: SceneDetailView | null;
  /** The last verb pressed. */
  readonly press: ScenePress;
  /** The last verb came after the last Link my file press and after what that press started. */
  readonly verbIsLatest: boolean;
  /** Carries out one verb for this scene and then reads its facts back. */
  readonly act: (verb: SceneBatchVerb) => void;
  /** Reads the scene and the setup again, after a read that did not reach Whisparr. */
  readonly readAgain: () => void;
  /** The last press on Link my file. */
  readonly linkPress: LinkFilePress;
  /** The run the last Link my file press started, or null where none was started. */
  readonly linkRun: Run | null;
  /** Starts the run that gives Whisparr the file Cove holds for this scene. */
  readonly linkFile: () => void;
}

// No body on any of them: which scene a verb touches is a path segment.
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
    // After a failure too: Exclude can unmonitor the scene and then get no answer. Not awaited: the
    // controls are released when the verb is answered, not when the read lands.
    onSettled: markStale,
    onError: (error) => {
      void rereadSetup(error);
    },
  });

  const link = useMutation({
    mutationFn: async () =>
      (await whisparrSyncLinkSceneFile({ path: { coveId }, throwOnError: true })).data,
    meta: OWN_FEEDBACK,
    // The run ends long after this answer, and what it changes is the scene's file. It is followed
    // here because the reader can leave the video first, which takes the hooks below away.
    onSuccess: (answer) => {
      if (answer.jobId === null) return;
      linkRuns.keep(queryClient, [coveId], { kind: "answered", sent: undefined, answer });
      whenFollowedRunEnds(queryClient, answer.jobId, markStale);
    },
    onError: (error) => {
      void rereadSetup(error);
    },
  });
  const [left] = useState(() => linkRuns.left(queryClient, [coveId]));
  const linkPress = link.isIdle && left !== undefined ? left : pressOf(link);
  const jobId = linkPress.kind === "answered" ? linkPress.answer.jobId : null;

  const status = useQuery(followRunOptions(jobId));
  const linkRun = followedRun(jobId, status);
  linkRuns.useForgetOnceOver([coveId], linkRun);

  const linkEndedAt =
    linkRun === null || linkRun.kind === "underWay"
      ? null
      : Math.max(status.dataUpdatedAt, status.errorUpdatedAt);

  const query = useQuery({
    ...whisparrSyncGetSceneDetailOptions({ path: { coveId } }),
    retry: retryUnlessRefused,
    // The run queues a ManualImport command and ends without waiting for it. Whisparr runs the
    // command later, so a read made as the run ends can still find no file. A read that did not
    // reach Whisparr names no missing file, and does not show that the import is over.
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
