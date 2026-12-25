/**
 * One entity's monitoring data layer: the only place that reads or changes what Whisparr monitors.
 *
 * Loading, answered and failed stay distinct all the way through, because a control that is still
 * reading must never paint the state it does not have yet.
 */
import { useEffect } from "react";
import { useMutation, useQuery, useQueryClient, type UseQueryResult } from "@tanstack/react-query";
import {
  whisparrSyncAddAllMissing,
  whisparrSyncGetJobStatusOptions,
  whisparrSyncGetMissingPageQueryKey,
  whisparrSyncGetMonitoringOptions,
  whisparrSyncGetMonitoringQueryKey,
  whisparrSyncMonitor,
  whisparrSyncReflectOwned,
  whisparrSyncSearchAllMonitored,
  whisparrSyncSetMonitorScope,
  whisparrSyncUnmonitor,
  type BulkJobStatus,
  type EntityMonitoringView,
  type MonitorEntityRequest,
  type MonitorRefusalKind,
  type MonitorScope,
  type WhisparrEntityKind,
} from "../wire";
import { OWN_FEEDBACK } from "../common/lib/ownFeedback";
import { pollDelayMs, retryStatusRead, runHasStopped } from "../common/lib/runCompletion";
import { useReconnectPoll } from "../common/lib/useReconnectPoll";
import { isPermissionRefusal, retryUnlessRefused } from "../common/lib/wireErrors";
import {
  isReadinessRefusal,
  useRereadSetupOnRefusal,
  useSetupReadAgain,
} from "../common/lib/useSetupReadiness";
import { asyncReadOf, type AsyncRead } from "../common/ui/asyncRegionLogic";
import type {
  EntityRun,
  MonitorActionAnswer,
  MonitorActionRoute,
  SelectableKind,
} from "./monitorMenuLogic";

export interface Monitoring {
  readonly read: AsyncRead;
  /** The last read failed because Cove refused the caller, which a new read would meet again. */
  readonly readRefused: boolean;
  /** Null before any read has answered. */
  readonly view: EntityMonitoringView | null;
  /** An action is in flight, so the control is not pressable again. */
  readonly acting: boolean;
  /**
   * The last action produced no answer at all.
   *
   * Records that it produced none, never what the answer said. Whisparr can answer a refused add
   * with a stack trace in the body, and a field holding that invites something to render it.
   */
  readonly actionFailed: boolean;
  /**
   * What the instance refused the last action for, or null.
   *
   * Held apart from the view's own refusal, and outranking it: the read route composes no add, so
   * it can never answer the two add-defaults kinds, and the read that follows every action
   * answers with no refusal.
   */
  readonly actionRefusal: MonitorRefusalKind | null;
  /**
   * The scope the last action left the entity monitored at, where that action changed the entity
   * directly rather than starting a run. Null otherwise.
   */
  readonly monitoredScope: MonitorScope | null;
  /** The background run the last action started, or null where it started none. */
  readonly run: EntityRun | null;
  /**
   * Carries out one verb for this entity and then reads the state back.
   *
   * @param verb the route this verb is served at, off the entity's own base
   * @param body what that route is sent. Only monitor and scope read one.
   */
  readonly act: (verb: MonitorActionRoute, body: MonitorEntityRequest) => void;
  /** Reads the entity and the setup again, after a read that did not reach Whisparr. */
  readonly readAgain: () => void;
}

const MONITOR_ACTIONS = {
  monitor: (path, body) => whisparrSyncMonitor({ path, body, throwOnError: true }),
  unmonitor: (path) => whisparrSyncUnmonitor({ path, throwOnError: true }),
  scope: (path, body) => whisparrSyncSetMonitorScope({ path, body, throwOnError: true }),
  "search-all-monitored": (path) => whisparrSyncSearchAllMonitored({ path, throwOnError: true }),
  "reflect-owned": (path) => whisparrSyncReflectOwned({ path, throwOnError: true }),
  "add-all-missing": (path) => whisparrSyncAddAllMissing({ path, throwOnError: true }),
} satisfies Record<
  MonitorActionRoute,
  (path: MonitoredEntity, body: MonitorEntityRequest) => Promise<{ data: MonitorActionAnswer }>
>;

interface MonitoredEntity {
  readonly kind: WhisparrEntityKind;
  readonly coveId: number;
}

// A failed status read reports nothing rather than a guess: the host's own job list reports the run.
function entityRun(
  jobId: string | null,
  status: UseQueryResult<BulkJobStatus, unknown>,
): EntityRun | null {
  if (jobId === null || status.isError) return null;
  if (status.data === undefined || !runHasStopped(status.data.status)) return { state: "running" };
  return status.data.status === "completed"
    ? { state: "completed", summary: status.data.summary }
    : { state: "stopped" };
}

interface MonitorAction {
  readonly entity: MonitoredEntity;
  readonly verb: MonitorActionRoute;
  readonly body: MonitorEntityRequest;
}

export function useMonitoring(kind: SelectableKind, coveId: number): Monitoring {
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

  const mutation = useMutation({
    mutationFn: async ({ entity, verb, body }: MonitorAction): Promise<MonitorActionAnswer> =>
      (await MONITOR_ACTIONS[verb](entity, body)).data,
    meta: OWN_FEEDBACK,
    // The Missing tab beside this control lists what the reader does not own, and a verb here
    // changes that list too.
    onSuccess: (_answer, { entity }) => {
      void queryClient.invalidateQueries({
        queryKey: whisparrSyncGetMonitoringQueryKey({ path: entity }),
      });
      void queryClient.invalidateQueries({
        queryKey: whisparrSyncGetMissingPageQueryKey({ path: entity }),
      });
    },
    onError: rereadSetup,
  });

  // The host keeps this component across a navigation between two entity pages, so an action
  // started on the first can settle after the second has mounted. Its outcome is not this entity's.
  const own =
    mutation.variables?.entity.kind === kind && mutation.variables.entity.coveId === coveId;

  // A refusal is read off the press rather than off the read that follows it, because that read
  // composes no add.
  const answer = own && mutation.isSuccess ? mutation.data : null;
  const actionRefusal = answer !== null && answer.refusal !== "none" ? answer.refusal : null;
  const jobId = answer?.jobId ?? null;
  const verb = own ? mutation.variables?.verb : undefined;
  const monitoredScope =
    answer !== null &&
    actionRefusal === null &&
    jobId === null &&
    (verb === "monitor" || verb === "scope") &&
    answer.monitored === true
      ? (answer.scope ?? null)
      : null;

  const status = useQuery({
    ...whisparrSyncGetJobStatusOptions({ path: { jobId: jobId ?? "" } }),
    enabled: jobId !== null,
    retry: retryStatusRead,
    staleTime: Infinity,
    refetchInterval: (query) =>
      query.state.status === "error" ||
      (query.state.data !== undefined && runHasStopped(query.state.data.status))
        ? false
        : pollDelayMs(query.state.dataUpdateCount),
  });
  const run = entityRun(jobId, status);

  // The run changes what the entity's read and its Missing tab answer, and it ends long after the
  // answer that started it. A follow that failed says nothing about the run, which can have ended.
  const runEnded = status.isError || (run !== null && run.state !== "running");
  useEffect(() => {
    if (!runEnded) return;
    void queryClient.invalidateQueries({
      queryKey: whisparrSyncGetMonitoringQueryKey({ path: { kind, coveId } }),
    });
    void queryClient.invalidateQueries({
      queryKey: whisparrSyncGetMissingPageQueryKey({ path: { kind, coveId } }),
    });
  }, [runEnded, queryClient, kind, coveId]);

  const setupAgain = useSetupReadAgain();

  return {
    read: { ...asyncReadOf(query), reading: query.isFetching || setupAgain.pending },
    readRefused: isPermissionRefusal(query.error),
    view: query.data ?? null,
    acting: own && mutation.isPending,
    // A setup or permission refusal is stated by the reading it brings in, not as a failure to try
    // again.
    actionFailed: own && mutation.isError && !isReadinessRefusal(mutation.error),
    actionRefusal,
    monitoredScope,
    run,
    act: (verb, body) => {
      mutation.mutate({ entity: { kind, coveId }, verb, body });
    },
    readAgain: () => {
      setupAgain.readAgain(() => void query.refetch());
    },
  };
}
