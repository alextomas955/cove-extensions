import { useCallback } from "react";
import { useIsMutating, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import {
  whisparrSyncAddMyScenes,
  whisparrSyncGetMissingPageQueryKey,
  whisparrSyncGetMonitoringOptions,
  whisparrSyncGetMonitoringQueryKey,
  whisparrSyncMonitor,
  whisparrSyncGetQualityProfilesQueryKey,
  whisparrSyncLinkFiles,
  whisparrSyncSearchAllMonitored,
  whisparrSyncSetEntityQualityProfile,
  whisparrSyncSetStudioSearchName,
  whisparrSyncUnmonitor,
  type EntityMonitoringView,
  type MonitorEntityRequest,
  type WhisparrEntityKind,
} from "../wire";
import { announceCardsChanged } from "../common/lib/cardsChanged";
import { OWN_FEEDBACK } from "../common/lib/ownFeedback";
import { keptRuns } from "../common/lib/keptRuns";
import { pressOf } from "../common/lib/press";
import type { Run } from "../common/lib/run";
import { useReconnectPoll } from "../common/lib/useReconnectPoll";
import { isPermissionRefusal, retryUnlessRefused } from "../common/lib/wireErrors";
import { useRereadSetupOnRefusal, useSetupReadAgain } from "../common/lib/useSetup";
import { asyncReadOf, type AsyncRead } from "../common/ui/asyncRead";
import {
  showsStateAskedFor,
  type MonitorAction,
  type MonitorActionAnswer,
  type MonitorAsk,
  type MonitorPress,
  type PlainActionRoute,
} from "./monitorPress";

export interface Monitoring {
  readonly read: AsyncRead;
  /** A new read would be refused again. */
  readonly readRefused: boolean;
  readonly view: EntityMonitoringView | null;
  /** Held apart from the view: the read that follows every action answers with no refusal. */
  readonly press: MonitorPress;
  /**
   * A press waits for its answer, or for the read that shows what it changed. The press can come
   * from this page before the user left it and came back.
   */
  readonly changing: boolean;
  readonly run: Run | null;
  readonly act: (ask: MonitorAsk) => void;
  readonly readAgain: () => void;
}

interface EntityPath {
  kind: WhisparrEntityKind;
  coveId: number;
}

const ROUTE_REQUEST = {
  monitor: (path, body) => whisparrSyncMonitor({ path, body, throwOnError: true }),
  unmonitor: (path) => whisparrSyncUnmonitor({ path, throwOnError: true }),
  "search-all-monitored": (path) => whisparrSyncSearchAllMonitored({ path, throwOnError: true }),
  "link-files": async (path) => {
    const { data } = await whisparrSyncLinkFiles({ path, throwOnError: true });
    return { data: { jobId: data.jobId, refusal: { kind: data.refusal } } };
  },
  "add-my-scenes": (path) => whisparrSyncAddMyScenes({ path, throwOnError: true }),
} satisfies Record<
  PlainActionRoute,
  (path: EntityPath, body: MonitorEntityRequest) => Promise<{ data: MonitorActionAnswer }>
>;

async function send(path: EntityPath, ask: MonitorAsk): Promise<MonitorActionAnswer> {
  switch (ask.verb) {
    case "quality-profile": {
      const body = { qualityProfileId: ask.profile.id };
      return (await whisparrSyncSetEntityQualityProfile({ path, body, throwOnError: true })).data;
    }
    case "search-name": {
      const body = { searchName: ask.name };
      return (await whisparrSyncSetStudioSearchName({ path, body, throwOnError: true })).data;
    }
    default:
      return (await ROUTE_REQUEST[ask.verb](path, { scope: ask.scope })).data;
  }
}

const runs = keptRuns<MonitorPress>("monitoring");

export function useMonitoring(kind: WhisparrEntityKind, coveId: number): Monitoring {
  const queryClient = useQueryClient();
  const reconnectPoll = useReconnectPoll<EntityMonitoringView>(
    (state) => state.data?.refusal.kind === "didNotReachWhisparr",
  );
  const query = useQuery({
    ...whisparrSyncGetMonitoringOptions({ path: { kind, coveId } }),
    refetchInterval: reconnectPoll,
    retry: retryUnlessRefused,
  });
  const rereadSetup = useRereadSetupOnRefusal();

  // A verb here changes the Missing tab's list, and it changes videos that no answer names.
  const markStale = useCallback(() => {
    void queryClient.invalidateQueries({
      queryKey: whisparrSyncGetMonitoringQueryKey({ path: { kind, coveId } }),
    });
    void queryClient.invalidateQueries({
      queryKey: whisparrSyncGetMissingPageQueryKey({ path: { kind, coveId } }),
    });
    // A profile that was chosen can be gone from Whisparr.
    void queryClient.invalidateQueries({ queryKey: whisparrSyncGetQualityProfilesQueryKey() });
    announceCardsChanged("video", "all");
  }, [queryClient, kind, coveId]);

  const mutationKey = ["whisparr-sync", "monitoring", kind, coveId];
  const mutation = useMutation({
    mutationKey,
    mutationFn: (sent: MonitorAction) => send({ kind, coveId }, sent),
    meta: OWN_FEEDBACK,
    // The run ends long after the answer that started it.
    onSuccess: (answer, sent) =>
      runs.started(queryClient, [kind, coveId], { kind: "answered", sent, answer }, markStale),
    // After a failure too: the change can reach Whisparr and its answer not reach the browser.
    onSettled: markStale,
    onError: (error) => {
      void rereadSetup(error);
    },
  });

  const press = runs.usePress([kind, coveId], pressOf(mutation));
  const { run } = runs.useRun([kind, coveId], press);

  const pressIsOut = useIsMutating({ mutationKey }) > 0;
  // Not every read: Cove also repeats one by itself, such as on a return to the browser tab.
  const readsAChange =
    query.isFetching &&
    queryClient.getQueryState(whisparrSyncGetMonitoringQueryKey({ path: { kind, coveId } }))
      ?.isInvalidated === true;

  const setupAgain = useSetupReadAgain();

  return {
    read: { ...asyncReadOf(query), reading: query.isFetching || setupAgain.pending },
    readRefused: isPermissionRefusal(query.error),
    view: query.data ?? null,
    press,
    changing: pressIsOut || readsAChange,
    run,
    act: (ask) =>
      mutation.mutate({ ...ask, alreadyShown: showsStateAskedFor(query.data ?? null, ask) }),
    readAgain: () => setupAgain.readAgain(() => void query.refetch()),
  };
}
