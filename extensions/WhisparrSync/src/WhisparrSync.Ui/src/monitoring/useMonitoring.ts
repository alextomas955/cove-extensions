/**
 * One entity's monitoring data layer: the only place that reads or changes what Whisparr monitors.
 *
 * Loading, answered and failed stay distinct all the way through, because a control that is still
 * reading must never paint the state it does not have yet.
 */
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import {
  whisparrSyncAddAllMissing,
  whisparrSyncGetMissingPageQueryKey,
  whisparrSyncGetMonitoringOptions,
  whisparrSyncGetMonitoringQueryKey,
  whisparrSyncMonitor,
  whisparrSyncReflectOwned,
  whisparrSyncSearchAllMonitored,
  whisparrSyncSetMonitorScope,
  whisparrSyncUnmonitor,
  type EntityMonitoringView,
  type MonitorEntityRequest,
  type MonitorRefusalKind,
  type WhisparrEntityKind,
} from "../wire";
import { OWN_FEEDBACK } from "../common/lib/ownFeedback";
import type { AsyncRead } from "../common/ui/asyncRegionLogic";
import {
  monitorRefusalIn,
  reflectOwnedSkipIn,
  type MonitorActionAnswer,
  type MonitorActionRoute,
  type ReflectOwnedSkip,
} from "./monitorMenuLogic";

export interface Monitoring {
  readonly read: AsyncRead;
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
  /** The reason the last action was answered and did nothing, or null. */
  readonly actionSkip: ReflectOwnedSkip | null;
  /**
   * What the instance refused the last action for, or null.
   *
   * Held apart from the view's own refusal, and outranking it: the read route composes no add, so
   * it can never answer the two add-defaults kinds, and the read that follows every action
   * answers with no refusal.
   */
  readonly actionRefusal: MonitorRefusalKind | null;
  /**
   * Carries out one verb for this entity and then reads the state back.
   *
   * @param verb the route this verb is served at, off the entity's own base
   * @param body what that route is sent. Only monitor and scope read one.
   */
  readonly act: (verb: MonitorActionRoute, body: MonitorEntityRequest) => void;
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

interface MonitorAction {
  readonly entity: MonitoredEntity;
  readonly verb: MonitorActionRoute;
  readonly body: MonitorEntityRequest;
}

export function useMonitoring(kind: WhisparrEntityKind, coveId: number): Monitoring {
  const queryClient = useQueryClient();
  const query = useQuery(whisparrSyncGetMonitoringOptions({ path: { kind, coveId } }));

  const mutation = useMutation({
    mutationFn: async ({ entity, verb, body }: MonitorAction) =>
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
  });

  // The host keeps this component across a navigation between two entity pages, so an action
  // started on the first can settle after the second has mounted. Its outcome is not this entity's.
  const own =
    mutation.variables?.entity.kind === kind && mutation.variables.entity.coveId === coveId;

  // A refusal is read off the press rather than off the read that follows it, because that read
  // composes no add.
  const answer = own && mutation.isSuccess ? mutation.data : null;
  const refusal = monitorRefusalIn(answer);
  const actionRefusal = refusal !== null && refusal !== "none" ? refusal : null;

  return {
    read: {
      reading: query.isFetching,
      failed: query.isError,
      hasContent: query.data !== undefined,
    },
    view: query.data ?? null,
    acting: own && mutation.isPending,
    actionFailed: own && mutation.isError,
    actionSkip: actionRefusal === null ? reflectOwnedSkipIn(answer) : null,
    actionRefusal,
    act: (verb, body) => {
      mutation.mutate({ entity: { kind, coveId }, verb, body });
    },
  };
}
