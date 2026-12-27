/**
 * One entity's monitoring data layer: the only place that reads or changes what Whisparr monitors.
 *
 * Loading, answered and failed stay distinct all the way through, because a control that is still
 * reading must never paint the state it does not have yet.
 */
import { useCallback, useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import {
  whisparrSyncAddMyScenes,
  whisparrSyncGetMissingPageQueryKey,
  whisparrSyncGetMonitoringOptions,
  whisparrSyncGetMonitoringQueryKey,
  whisparrSyncMonitor,
  whisparrSyncLinkFiles,
  whisparrSyncSearchAllMonitored,
  whisparrSyncSetMonitorScope,
  whisparrSyncUnmonitor,
  type EntityMonitoringView,
  type MonitorEntityRequest,
  type MonitorScope,
  type WhisparrEntityKind,
} from "../wire";
import { announceCardsChanged } from "../common/lib/cardsChanged";
import { OWN_FEEDBACK } from "../common/lib/ownFeedback";
import { keptRuns } from "../common/lib/keptRuns";
import { pressOf } from "../common/lib/pressLogic";
import { followedRun, type Run } from "../common/lib/run";
import { followRunOptions, whenFollowedRunEnds } from "../common/lib/runCompletion";
import { useReconnectPoll } from "../common/lib/useReconnectPoll";
import { isPermissionRefusal, retryUnlessRefused } from "../common/lib/wireErrors";
import { useRereadSetupOnRefusal, useSetupReadAgain } from "../common/lib/useSetup";
import { asyncReadOf, type AsyncRead } from "../common/ui/asyncRegionLogic";
import type { MonitorActionRoute } from "./monitorActionsLogic";
import {
  showsStateAskedFor,
  type MonitorAction,
  type MonitorActionAnswer,
  type MonitorPress,
} from "./monitorPressLogic";

export interface Monitoring {
  readonly read: AsyncRead;
  /** The last read failed because Cove refused the caller, which a new read would meet again. */
  readonly readRefused: boolean;
  /** Null before any read has answered. */
  readonly view: EntityMonitoringView | null;
  /**
   * The last action. Held apart from the view, whose read composes no add: a refusal for want of an
   * add default is in this answer alone, and the read that follows every action answers with no
   * refusal.
   */
  readonly press: MonitorPress;
  /** The background run the last action started, or null where it started none. */
  readonly run: Run | null;
  /**
   * Carries out one verb for this entity and then reads the state back.
   *
   * @param scope the scope the route is sent, or null where the verb names none
   */
  readonly act: (verb: MonitorActionRoute, scope: MonitorScope | null) => void;
  /** Reads the entity and the setup again, after a read that did not reach Whisparr. */
  readonly readAgain: () => void;
}

const ROUTE_REQUEST = {
  monitor: (path, body) => whisparrSyncMonitor({ path, body, throwOnError: true }),
  unmonitor: (path) => whisparrSyncUnmonitor({ path, throwOnError: true }),
  scope: (path, body) => whisparrSyncSetMonitorScope({ path, body, throwOnError: true }),
  "search-all-monitored": (path) => whisparrSyncSearchAllMonitored({ path, throwOnError: true }),
  "link-files": (path) => whisparrSyncLinkFiles({ path, throwOnError: true }),
  "add-my-scenes": (path) => whisparrSyncAddMyScenes({ path, throwOnError: true }),
} satisfies Record<
  MonitorActionRoute,
  (
    path: { kind: WhisparrEntityKind; coveId: number },
    body: MonitorEntityRequest,
  ) => Promise<{ data: MonitorActionAnswer }>
>;

const runs = keptRuns<MonitorPress>("monitoring");

export function useMonitoring(kind: WhisparrEntityKind, coveId: number): Monitoring {
  const queryClient = useQueryClient();
  const reconnectPoll = useReconnectPoll<EntityMonitoringView>(
    (state) => state.data?.refusal === "didNotReachWhisparr",
  );
  const query = useQuery({
    ...whisparrSyncGetMonitoringOptions({ path: { kind, coveId } }),
    refetchInterval: reconnectPoll,
    retry: retryUnlessRefused,
  });
  const rereadSetup = useRereadSetupOnRefusal();

  // The Missing tab beside this control lists what the reader does not own, and a verb here changes
  // that list too. It also changes videos listed under the control, and no answer says which ones.
  const markStale = useCallback(() => {
    void queryClient.invalidateQueries({
      queryKey: whisparrSyncGetMonitoringQueryKey({ path: { kind, coveId } }),
    });
    void queryClient.invalidateQueries({
      queryKey: whisparrSyncGetMissingPageQueryKey({ path: { kind, coveId } }),
    });
    announceCardsChanged("video", "all");
  }, [queryClient, kind, coveId]);

  const mutation = useMutation({
    mutationFn: async ({ verb, scope }: MonitorAction): Promise<MonitorActionAnswer> =>
      (await ROUTE_REQUEST[verb]({ kind, coveId }, { scope })).data,
    meta: OWN_FEEDBACK,
    // The run changes what the entity's read and its Missing tab answer, and it ends long after the
    // answer that started it.
    onSuccess: (answer, sent) => {
      if (answer.jobId == null) return;
      runs.keep(queryClient, [kind, coveId], { kind: "answered", sent, answer });
      whenFollowedRunEnds(queryClient, answer.jobId, markStale);
    },
    // After a failure too: the change can reach Whisparr and its answer not reach the browser.
    onSettled: markStale,
    onError: (error) => {
      void rereadSetup(error);
    },
  });

  const [left] = useState(() => runs.left(queryClient, [kind, coveId]));
  const press = mutation.isIdle && left !== undefined ? left : pressOf(mutation);
  const jobId = press.kind === "answered" ? (press.answer.jobId ?? null) : null;
  const status = useQuery(followRunOptions(jobId));
  const run = followedRun(jobId, status);
  runs.useForgetOnceOver([kind, coveId], run);

  const setupAgain = useSetupReadAgain();

  return {
    read: { ...asyncReadOf(query), reading: query.isFetching || setupAgain.pending },
    readRefused: isPermissionRefusal(query.error),
    view: query.data ?? null,
    press,
    run,
    act: (verb, scope) => {
      mutation.mutate({
        verb,
        scope,
        alreadyShown: showsStateAskedFor(query.data ?? null, verb, scope),
      });
    },
    readAgain: () => {
      setupAgain.readAgain(() => void query.refetch());
    },
  };
}
