import { useCallback } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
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
  whisparrSyncSetMonitorScope,
  whisparrSyncUnmonitor,
  type EntityMonitoringView,
  type MonitorEntityRequest,
  type WhisparrEntityKind,
} from "../wire";
import { announceCardsChanged } from "../common/lib/cardsChanged";
import { OWN_FEEDBACK } from "../common/lib/ownFeedback";
import { keptRuns } from "../common/lib/keptRuns";
import { monitoringChosen, useNewReleasesJob } from "../common/lib/newReleasesJob";
import { pressOf } from "../common/lib/pressLogic";
import type { Run } from "../common/lib/run";
import { useReconnectPoll } from "../common/lib/useReconnectPoll";
import { isPermissionRefusal, retryUnlessRefused } from "../common/lib/wireErrors";
import { useRereadSetupOnRefusal, useSetupReadAgain } from "../common/lib/useSetup";
import { asyncReadOf, type AsyncRead } from "../common/ui/asyncRegionLogic";
import type { MonitorActionRoute } from "./monitorActionsLogic";
import {
  showsStateAskedFor,
  type MonitorAction,
  type MonitorActionAnswer,
  type MonitorAsk,
  type MonitorPress,
} from "./monitorPressLogic";

export interface Monitoring {
  readonly read: AsyncRead;
  /** A new read would be refused again. */
  readonly readRefused: boolean;
  readonly view: EntityMonitoringView | null;
  /** Held apart from the view: the read that follows every action answers with no refusal. */
  readonly press: MonitorPress;
  readonly run: Run | null;
  /** A job waits or runs that will monitor the performer's new releases. */
  readonly newReleasesUnderWay: boolean;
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
  scope: (path, body) => whisparrSyncSetMonitorScope({ path, body, throwOnError: true }),
  "search-all-monitored": (path) => whisparrSyncSearchAllMonitored({ path, throwOnError: true }),
  "link-files": async (path) => {
    const { data } = await whisparrSyncLinkFiles({ path, throwOnError: true });
    return { data: { jobId: data.jobId, refusal: { kind: data.refusal } } };
  },
  "add-my-scenes": (path) => whisparrSyncAddMyScenes({ path, throwOnError: true }),
} satisfies Record<
  Exclude<MonitorActionRoute, "quality-profile">,
  (path: EntityPath, body: MonitorEntityRequest) => Promise<{ data: MonitorActionAnswer }>
>;

async function send(path: EntityPath, ask: MonitorAsk): Promise<MonitorActionAnswer> {
  const { data } =
    ask.verb === "quality-profile"
      ? await whisparrSyncSetEntityQualityProfile({
          path,
          body: { qualityProfileId: ask.profile.id },
          throwOnError: true,
        })
      : await ROUTE_REQUEST[ask.verb](path, { scope: ask.scope });
  return data;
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

  const mutation = useMutation({
    mutationFn: (sent: MonitorAction) => send({ kind, coveId }, sent),
    meta: OWN_FEEDBACK,
    // The run ends long after the answer that started it.
    onSuccess: (answer, sent) => {
      if (sent.verb === "monitor" || sent.verb === "unmonitor") {
        const jobId = sent.scope === "futureScenes" ? (answer.jobId ?? null) : null;
        monitoringChosen(queryClient, [kind, coveId], answer.refusal.kind, jobId);
      }
      runs.started(queryClient, [kind, coveId], { kind: "answered", sent, answer }, markStale);
    },
    // After a failure too: the change can reach Whisparr and its answer not reach the browser.
    onSettled: markStale,
    onError: (error) => {
      void rereadSetup(error);
    },
  });

  const press = runs.usePress([kind, coveId], pressOf(mutation));
  const { run } = runs.useRun([kind, coveId], press);
  const newReleases = useNewReleasesJob(kind, coveId);
  const overruled =
    kind === "performer" &&
    press.kind === "answered" &&
    press.sent.scope === "futureScenes" &&
    press.answer.jobId != null &&
    press.answer.jobId !== newReleases.jobId;

  const setupAgain = useSetupReadAgain();

  return {
    read: { ...asyncReadOf(query), reading: query.isFetching || setupAgain.pending },
    readRefused: isPermissionRefusal(query.error),
    view: query.data ?? null,
    press: overruled ? { kind: "atRest" } : press,
    run: overruled ? null : run,
    newReleasesUnderWay: newReleases.underWay,
    act: (ask) =>
      mutation.mutate({ ...ask, alreadyShown: showsStateAskedFor(query.data ?? null, ask) }),
    readAgain: () => setupAgain.readAgain(() => void query.refetch()),
  };
}
