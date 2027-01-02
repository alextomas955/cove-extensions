import { useCallback, useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import {
  whisparrSyncAddScene,
  whisparrSyncExcludeScene,
  whisparrSyncGetQualityProfilesQueryKey,
  whisparrSyncGetSceneDetailOptions,
  whisparrSyncGetSceneDetailQueryKey,
  whisparrSyncLinkSceneFile,
  whisparrSyncMonitorScene,
  whisparrSyncRemoveSceneDownload,
  whisparrSyncRemoveSceneExclusion,
  whisparrSyncSearchScene,
  whisparrSyncSetSceneQualityProfile,
  whisparrSyncUnmonitorScene,
  type SceneActionResult,
  type SceneDetailView,
} from "../wire";
import { announceCardsChanged } from "../common/lib/cardsChanged";
import { runningIn } from "../common/lib/downloads";
import { keptRuns } from "../common/lib/keptRuns";
import { OWN_FEEDBACK } from "../common/lib/ownFeedback";
import { pressOf } from "../common/lib/press";
import type { RemovalPress } from "../common/lib/removalLine";
import type { Run } from "../common/lib/run";
import { useKeptMutation } from "../common/lib/useKeptMutation";
import { useRereadSetupOnRefusal, useSetupReadAgain } from "../common/lib/useSetup";
import { isPermissionRefusal, retryUnlessRefused } from "../common/lib/wireErrors";
import { asyncReadOf, type AsyncRead } from "../common/ui/asyncRead";
import type { SceneVerb } from "../common/ui/copy";
import type { LinkFilePress, SceneAsk, ScenePress } from "./scenePress";

export interface SceneDetail {
  readonly read: AsyncRead;
  /** A new read would be refused again. */
  readonly readRefused: boolean;
  readonly view: SceneDetailView | null;
  readonly press: ScenePress;
  /**
   * The press that came last. Link my file counts from the end of what it started, and also where
   * nothing was pressed.
   */
  readonly latest: "action" | "removal" | "linkFile";
  readonly act: (ask: SceneAsk) => void;
  /** Waits until the scene is read again, so its line and the tab say the same. */
  readonly removal: RemovalPress<void>;
  readonly removeDownloads: () => void;
  readonly readAgain: () => void;
  readonly linkPress: LinkFilePress;
  readonly linkRun: Run | null;
  /** Gives Whisparr the file Cove has for this scene. */
  readonly linkFile: () => void;
  /** Reads the scene again until the download shows. Whisparr can have a release that Cove sent. */
  readonly releaseWasSent: () => void;
}

const SCENE_VERBS = {
  add: whisparrSyncAddScene,
  monitor: whisparrSyncMonitorScene,
  unmonitor: whisparrSyncUnmonitorScene,
  search: whisparrSyncSearchScene,
  exclude: whisparrSyncExcludeScene,
  removeExclusion: whisparrSyncRemoveSceneExclusion,
} satisfies Record<SceneVerb, unknown>;

async function send(coveId: number, ask: SceneAsk): Promise<SceneActionResult> {
  const path = { coveId };
  if (typeof ask === "string") {
    return (await SCENE_VERBS[ask]({ path, throwOnError: true })).data;
  }
  const { data } = await whisparrSyncSetSceneQualityProfile({
    path,
    body: { qualityProfileId: ask.profile.id },
    throwOnError: true,
  });
  return data;
}

const FILE_IMPORT_REREAD_MS = 2_000;

// After this the warning stays until the tab is opened again, so an import Whisparr refused does
// not keep the tab asking.
const FILE_IMPORT_WAIT_MS = 120_000;

const SENT_RELEASE_REREAD_MS = 5_000;

// Whisparr reads its download client about once a minute, and shows no download before that.
const SENT_RELEASE_WAIT_MS = 120_000;

const linkRuns = keptRuns<LinkFilePress>("sceneLink");

export function useSceneDetail(coveId: number): SceneDetail {
  const queryClient = useQueryClient();
  const rereadSetup = useRereadSetupOnRefusal();

  /** Settles once the scene is read again. */
  const readBack = useCallback((): Promise<void> => {
    const read = queryClient.invalidateQueries({
      queryKey: whisparrSyncGetSceneDetailQueryKey({ path: { coveId } }),
    });
    // A profile that was chosen can be gone from Whisparr.
    void queryClient.invalidateQueries({ queryKey: whisparrSyncGetQualityProfilesQueryKey() });
    // The badges on Cove's cards are not in the query cache.
    announceCardsChanged("video", [coveId]);
    return read;
  }, [queryClient, coveId]);
  const markStale = useCallback(() => void readBack(), [readBack]);

  const mutation = useMutation({
    mutationFn: (ask: SceneAsk) => send(coveId, ask),
    meta: OWN_FEEDBACK,
    // After a failure too: Exclude can unmonitor the scene and then get no answer. Not awaited, so
    // the controls are released when the verb is answered.
    onSettled: markStale,
    onError: (error) => {
      void rereadSetup(error);
    },
  });

  // The server waits for Whisparr's queue, and Cove takes the tab away when another one is opened.
  const removal = useKeptMutation({
    mutationKey: ["whisparr-sync", "remove-download", coveId],
    mutationFn: async () =>
      (await whisparrSyncRemoveSceneDownload({ path: { coveId }, throwOnError: true })).data,
    meta: OWN_FEEDBACK,
    onSettled: readBack,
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

  const [releaseSentAt, setReleaseSentAt] = useState<number | null>(null);

  const query = useQuery({
    ...whisparrSyncGetSceneDetailOptions({ path: { coveId } }),
    retry: retryUnlessRefused,
    // The run queues a ManualImport command in Whisparr and ends without waiting for it, so a read
    // made as the run ends can still find no file.
    refetchInterval: ({ state: { data } }) => {
      if (
        linkEndedAt !== null &&
        (data?.coveFileNotInWhisparr === true || data?.refusal === "didNotReachWhisparr") &&
        Date.now() + FILE_IMPORT_REREAD_MS <= linkEndedAt + FILE_IMPORT_WAIT_MS
      ) {
        return FILE_IMPORT_REREAD_MS;
      }
      return releaseSentAt !== null &&
        runningIn(data?.downloads ?? []).length === 0 &&
        Date.now() < releaseSentAt + SENT_RELEASE_WAIT_MS
        ? SENT_RELEASE_REREAD_MS
        : false;
    },
  });

  const setupAgain = useSetupReadAgain();
  const linkedAt = Math.max(link.submittedAt, linkEndedAt ?? 0);
  const actedLast = mutation.submittedAt > linkedAt ? "action" : "linkFile";

  return {
    read: { ...asyncReadOf(query), reading: query.isFetching || setupAgain.pending },
    readRefused: isPermissionRefusal(query.error),
    view: query.data ?? null,
    press: pressOf(mutation),
    latest: removal.submittedAt > Math.max(mutation.submittedAt, linkedAt) ? "removal" : actedLast,
    act: (ask) => mutation.mutate(ask),
    removal: removal.press,
    removeDownloads: () => removal.mutate(),
    readAgain: () => setupAgain.readAgain(() => void query.refetch()),
    linkPress,
    linkRun,
    linkFile: () => link.mutate(),
    releaseWasSent: () => {
      setReleaseSentAt(Date.now());
      markStale();
    },
  };
}
