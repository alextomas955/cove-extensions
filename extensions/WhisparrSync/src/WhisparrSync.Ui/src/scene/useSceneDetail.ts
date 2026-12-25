/** One scene's data layer: the only place that reads what Whisparr holds for a video. */
import { useEffect } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import {
  whisparrSyncAddScene,
  whisparrSyncExcludeScene,
  whisparrSyncGetJobStatusOptions,
  whisparrSyncGetSceneDetailOptions,
  whisparrSyncGetSceneDetailQueryKey,
  whisparrSyncLinkSceneFile,
  whisparrSyncMonitorScene,
  whisparrSyncRemoveSceneExclusion,
  whisparrSyncSearchScene,
  whisparrSyncUnmonitorScene,
  type SceneDetailView,
  type SceneRefusalKind,
} from "../wire";
import { announceCardsChanged } from "../common/lib/cardsChanged";
import { OWN_FEEDBACK } from "../common/lib/ownFeedback";
import { pollDelayMs, retryStatusRead, runHasStopped } from "../common/lib/runCompletion";
import {
  isReadinessRefusal,
  useRereadSetupOnRefusal,
  useSetupReadAgain,
} from "../common/lib/useSetupReadiness";
import { isPermissionRefusal, retryUnlessRefused } from "../common/lib/wireErrors";
import { asyncReadOf, type AsyncRead } from "../common/ui/asyncRegionLogic";
import type { SceneLinkRun, SceneVerb } from "./sceneControlLogic";

export interface SceneDetail {
  readonly read: AsyncRead;
  /** The last read failed because Cove refused the caller, which a new read would meet again. */
  readonly readRefused: boolean;
  /** Null before any read has answered. */
  readonly view: SceneDetailView | null;
  /** The last verb pressed for this scene, or null. */
  readonly actionVerb: SceneVerb | null;
  /** A verb is in flight, so no control on the tab is pressable. */
  readonly acting: boolean;
  /**
   * The last verb produced no answer at all. It holds no answer body: Whisparr can answer a
   * refused verb with a body carrying a full stack trace.
   */
  readonly actionFailed: boolean;
  readonly actionRefusal: SceneRefusalKind | null;
  /** The last search was read back off the instance under its own command id. */
  readonly searchIsWithWhisparr: boolean;
  /** The last verb came after the last Link my file press and after what that press started. */
  readonly verbIsLatest: boolean;
  /** Carries out one verb for this scene and then reads its facts back. */
  readonly act: (verb: SceneVerb) => void;
  /** Reads the scene and the setup again, after a read that did not reach Whisparr. */
  readonly retry: () => void;
  /** A Link my file press is on its way. */
  readonly linking: boolean;
  /** The last Link my file press produced no answer at all. */
  readonly linkFailed: boolean;
  readonly linkRefusal: SceneRefusalKind | null;
  /** The run the last Link my file press started, or null where none was started. */
  readonly linkRun: SceneLinkRun | null;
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
} satisfies Record<SceneVerb, unknown>;

const FILE_IMPORT_REREAD_MS = 2_000;

// After this the warning stays until the tab is opened again, so an import Whisparr refused does
// not keep the tab asking.
const FILE_IMPORT_WAIT_MS = 120_000;

interface SceneAction {
  readonly coveId: number;
  readonly verb: SceneVerb;
}

export function useSceneDetail(coveId: number): SceneDetail {
  const queryClient = useQueryClient();
  const rereadSetup = useRereadSetupOnRefusal();

  const mutation = useMutation({
    mutationFn: async ({ coveId: id, verb }: SceneAction) =>
      (await SCENE_VERBS[verb]({ path: { coveId: id }, throwOnError: true })).data,
    meta: OWN_FEEDBACK,
    // After a failure too: Exclude can unmonitor the scene and then get no answer.
    onSettled: (_answer, _error, { coveId: id }) => {
      // Not awaited: the controls are released when the verb is answered, not when the read lands.
      void queryClient.invalidateQueries({
        queryKey: whisparrSyncGetSceneDetailQueryKey({ path: { coveId: id } }),
      });
      // The card badge on the list this page was reached from is cached for the browser's
      // lifetime, so without this it draws the state from before the verb once the reader
      // navigates back.
      announceCardsChanged("video", [id]);
    },
    onError: rereadSetup,
  });

  const link = useMutation({
    mutationFn: async (id: number) =>
      (await whisparrSyncLinkSceneFile({ path: { coveId: id }, throwOnError: true })).data,
    meta: OWN_FEEDBACK,
    onError: rereadSetup,
  });

  // The host keeps this tab across a navigation between two video pages, so a verb started on the
  // first can settle after the second has mounted. Its outcome is not this video's.
  const own = mutation.variables?.coveId === coveId;
  const answer = own && mutation.isSuccess ? mutation.data : null;
  const ownLink = link.variables === coveId;
  const linked = ownLink && link.isSuccess ? link.data : null;
  const jobId = linked?.jobId ?? null;

  const status = useQuery({
    ...whisparrSyncGetJobStatusOptions({ path: { jobId: jobId ?? "" } }),
    enabled: jobId !== null,
    retry: retryStatusRead,
    staleTime: Infinity,
    refetchInterval: (polled) =>
      polled.state.status === "error" ||
      (polled.state.data !== undefined && runHasStopped(polled.state.data.status))
        ? false
        : pollDelayMs(polled.state.dataUpdateCount),
  });
  const linkRun: SceneLinkRun | null =
    jobId === null || status.isError
      ? null
      : status.data === undefined || !runHasStopped(status.data.status)
        ? { state: "running" }
        : status.data.status === "completed"
          ? { state: "completed", summary: status.data.summary }
          : { state: "stopped" };

  // The run ends long after the answer that started it, and what it changes is the scene's file.
  const runEnded = linkRun !== null && linkRun.state !== "running";
  const linkEndedAt = runEnded ? status.dataUpdatedAt : null;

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

  // A follow that failed says nothing about the run, which can have ended.
  const followEnded = runEnded || status.isError;
  useEffect(() => {
    if (!followEnded) return;
    void queryClient.invalidateQueries({
      queryKey: whisparrSyncGetSceneDetailQueryKey({ path: { coveId } }),
    });
    announceCardsChanged("video", [coveId]);
  }, [followEnded, queryClient, coveId]);

  const setupAgain = useSetupReadAgain();

  return {
    read: { ...asyncReadOf(query), reading: query.isFetching || setupAgain.pending },
    readRefused: isPermissionRefusal(query.error),
    view: query.data ?? null,
    actionVerb: own ? (mutation.variables?.verb ?? null) : null,
    acting: own && mutation.isPending,
    // A setup or permission refusal is stated by the reading it brings in, not as a failure to try
    // again.
    actionFailed: own && mutation.isError && !isReadinessRefusal(mutation.error),
    actionRefusal: answer === null ? null : answer.refusal,
    searchIsWithWhisparr: answer?.searchIsWithWhisparr ?? false,
    verbIsLatest: own && mutation.submittedAt > Math.max(link.submittedAt, linkEndedAt ?? 0),
    act: (verb) => {
      mutation.mutate({ coveId, verb });
    },
    retry: () => {
      setupAgain.readAgain(() => void query.refetch());
    },
    linking: ownLink && link.isPending,
    linkFailed: ownLink && link.isError && !isReadinessRefusal(link.error),
    linkRefusal: linked === null ? null : linked.refusal,
    linkRun,
    linkFile: () => {
      mutation.reset();
      link.mutate(coveId);
    },
  };
}
