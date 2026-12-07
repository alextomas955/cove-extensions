/** One entity's catalogue data layer: the only place that reads a page of what is missing. */
import { useCallback, useEffect, useRef, useState, useSyncExternalStore } from "react";
import { keepPreviousData, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import {
  whisparrSyncGetMissingEntryOfferOptions,
  whisparrSyncGetMissingPage,
  whisparrSyncGetMissingPageOptions,
  whisparrSyncGetMissingPageQueryKey,
  whisparrSyncGetMonitoringOptions,
  whisparrSyncGetMonitoringQueryKey,
  whisparrSyncMonitorAllMissing,
  whisparrSyncMonitorMissingScene,
  whisparrSyncMonitorMissingSelection,
  whisparrSyncSearchMissingScene,
  whisparrSyncTrackMissingEntry,
  type MissingBulkEnqueued,
  type MissingBulkVerb,
  type MissingEntryMode,
  type MissingEntryOffer,
  type MissingPageView,
  type MissingTrackOutcome,
  type MonitorScope,
  type WhisparrEntityKind,
} from "../wire";
import { OWN_FEEDBACK } from "../common/lib/ownFeedback";
import { whenRunEnds } from "../common/lib/runCompletion";
import type { AsyncRead } from "../common/ui/asyncRegionLogic";
import { runOver, RUN_OVER_EVERYTHING } from "./missingRunLogic";
import { sceneActionIn, type CardVerb } from "./missingCardLogic";
import { selectionOutcomeIn } from "./missingSelectionLogic";
import type { MissingView } from "./missingUrlLogic";
import {
  createMissingStore,
  type MissingEntity,
  type MissingPresses,
  type MissingStore,
} from "./missingStore";

/**
 * What the add that makes an entity's catalogue exist is doing.
 *
 * A refusal carries the outcome the instance named, so the surface states which refusal it was.
 */
type TrackState =
  | { readonly kind: "atRest" }
  | { readonly kind: "inFlight" }
  | { readonly kind: "added" }
  | { readonly kind: "refused"; readonly outcome: MissingTrackOutcome };

/** What the read of how the entity can be added is doing. */
type EntryOfferState =
  | { readonly kind: "unread" }
  | { readonly kind: "reading" }
  | { readonly kind: "read"; readonly offer: MissingEntryOffer }
  | { readonly kind: "failed" };

interface MissingState extends MissingPresses {
  readonly read: AsyncRead;
  /** Null before any read has answered. */
  readonly view: MissingPageView | null;
  /** The entity's monitor scope; null where it has none, undefined before the read answers. */
  readonly scope: MonitorScope | null | undefined;
}

export interface Missing {
  readonly state: MissingState;
  /** Reads the current view again, keeping whatever is on screen while it runs. */
  readonly refresh: () => void;
  /** Marks one scene wanted in Whisparr. Acquires nothing. */
  readonly monitorScene: (providerSceneId: string) => void;
  /** Asks Whisparr to look for one scene. The one verb on this surface that downloads. */
  readonly searchScene: (providerSceneId: string) => void;
  /** Monitors the ticked scenes as one background run. Acquires nothing. */
  readonly monitorSelection: (providerSceneIds: readonly string[]) => void;
  /**
   * Stops monitoring the ticked scenes, as one background run.
   *
   * Retracts nothing already downloaded: what it changes is whether the instance goes on looking.
   */
  readonly unmonitorSelection: (providerSceneIds: readonly string[]) => void;
  /**
   * Marks everything the current narrowing covers wanted, as one background run. It sends no
   * scene identifiers; the server re-derives the set from the search and the facets in force.
   */
  readonly monitorAll: () => void;

  /**
   * Reads which ways the connected instance can be asked to add the entity.
   *
   * Called when the panel opens rather than on mount, so a reader who never opens it costs no
   * request.
   */
  readonly readEntryOffer: () => void;

  /** What that read answered, which the panel draws its rows from. */
  readonly entryOffer: EntryOfferState;

  /**
   * Adds the entity the way `mode` names, so the instance lists its scenes. Nothing is claimed
   * about the add until it has answered.
   */
  readonly trackEntity: (mode: MissingEntryMode) => void;

  /** What the add is doing, which the surface states beside the reason it clears. */
  readonly track: TrackState;
}

// The route takes the filter map as one string. Sorted, so the same filters make the same query
// key in whatever order the address listed them.
function filterKey(filters: Readonly<Record<string, string>>): string {
  return Object.entries(filters)
    .sort(([left], [right]) => (left < right ? -1 : left > right ? 1 : 0))
    .map(([key, value]) => `${encodeURIComponent(key)}:${encodeURIComponent(value)}`)
    .join(",");
}

// The narrowing the page read and the monitor-all run both send, so the set the server derives is
// the set the grid was showing.
interface Narrowing {
  readonly q?: string;
  readonly filters?: string;
}

function narrowingOf(q: string, filters: string): Narrowing {
  return {
    ...(q === "" ? {} : { q }),
    ...(filters === "" ? {} : { filters }),
  };
}

// The two verbs are separate routes rather than one route taking a flag, so which of them can
// make an instance download is a fact about the address.
const CARD_VERBS = {
  monitor: whisparrSyncMonitorMissingScene,
  search: whisparrSyncSearchMissingScene,
} satisfies Record<CardVerb, unknown>;

export function useMissing(kind: WhisparrEntityKind, coveId: number, view: MissingView): Missing {
  const queryClient = useQueryClient();

  // One store per page lifetime. A lazy useState initializer rather than a useMemo, because a memo
  // is a cache React may legitimately discard.
  const [store] = useState<MissingStore>(() => createMissingStore());
  const presses = useSyncExternalStore(store.subscribe, store.getSnapshot);

  const { page, sort, q } = view;
  const filters = filterKey(view.filters);

  // The server holds the instance's catalogue between page reads. Refresh is the one read that asks
  // it to read the instance again, so the flag rides the refetch Refresh starts and no other.
  const freshNext = useRef(false);
  const pageOptions = whisparrSyncGetMissingPageOptions({
    path: { kind, coveId },
    query: { page, ...(sort === null ? {} : { sort }), ...narrowingOf(q, filters) },
  });

  const pageQuery = useQuery({
    ...pageOptions,
    queryFn: async ({ queryKey, signal }) => {
      const fresh = freshNext.current;
      freshNext.current = false;
      const [asked] = queryKey;
      const { data } = await whisparrSyncGetMissingPage({
        ...asked,
        query: fresh ? { ...asked.query, fresh } : asked.query,
        signal,
        throwOnError: true,
      });
      return data;
    },
    // The previous page stays on screen while the next one is read, but never another entity's.
    placeholderData: (previous, previousQuery) => {
      const shown = previousQuery?.queryKey[0].path;
      return shown?.kind === kind && shown.coveId === coveId
        ? keepPreviousData(previous)
        : undefined;
    },
    // Every landed read puts the selection's outcome back at rest, so a read on window focus would
    // wipe a refusal the reader has not yet read.
    refetchOnWindowFocus: false,
  });

  useEffect(() => {
    store.mounted({ kind, coveId });
  }, [store, kind, coveId]);

  const { data: landedPage, isPlaceholderData, dataUpdatedAt } = pageQuery;
  useEffect(() => {
    if (landedPage === undefined || isPlaceholderData) return;
    store.landed({ kind, coveId }, landedPage);
  }, [store, kind, coveId, landedPage, isPlaceholderData, dataUpdatedAt]);

  const { refetch: refetchPage } = pageQuery;
  const refresh = useCallback(() => {
    freshNext.current = true;
    void refetchPage();
  }, [refetchPage]);

  // Every page and every narrowing of the entity, so a page the reader returns to is read again.
  const invalidateEntity = useCallback(
    (entity: MissingEntity) =>
      queryClient.invalidateQueries({
        queryKey: whisparrSyncGetMissingPageQueryKey({ path: entity }),
      }),
    [queryClient],
  );

  const cardAction = useMutation({
    mutationFn: async (press: {
      entity: MissingEntity;
      verb: CardVerb;
      providerSceneId: string;
    }) => {
      const { data } = await CARD_VERBS[press.verb]({
        path: { ...press.entity, providerSceneId: press.providerSceneId },
        throwOnError: true,
      });
      return data;
    },
    meta: OWN_FEEDBACK,
    onMutate: ({ entity, verb, providerSceneId }) => {
      store.beginCardAction(entity, providerSceneId, verb);
    },
    onSuccess: (answered, { entity, providerSceneId }) => {
      // An answer nothing can be read from counts as no answer: the card must not paint a state
      // from a body it could not understand.
      const result = sceneActionIn(answered);
      if (result === null) {
        store.cardActionFailed(entity, providerSceneId);
        return;
      }

      store.cardActionSettled(entity, providerSceneId, result);

      // The pill holds what the press answered until this read lands, and then follows the read:
      // what the instance holds is its own to state, not the press's to claim.
      if (result.refusal === "none") void invalidateEntity(entity);
    },
    onError: (_error, { entity, providerSceneId }) => {
      store.cardActionFailed(entity, providerSceneId);
    },
  });

  // Only a run that started has an end to wait for. A refusal names no job, and waiting on one
  // would put the selection back at rest and wipe the reason the press just stated.
  const settleBulk = (entity: MissingEntity, answered: MissingBulkEnqueued) => {
    store.bulkSettled(entity, selectionOutcomeIn(answered));
    const jobId = answered.jobId;
    if (jobId === null || jobId === "") return;

    // The run marks scenes one at a time, so the pills it changes are read again once it has
    // stopped rather than painted from what was asked for. Until then the cards it covers say they
    // are being worked through.
    void whenRunEnds(jobId).then(() => {
      void invalidateEntity(entity);
      store.runEnded(entity, jobId);
    });
  };

  const bulkFailed = (entity: MissingEntity) => {
    store.bulkSettled(entity, { kind: "refused", refusal: "notStarted" });
  };

  const selection = useMutation({
    // The ticked ids and nothing else. No catalogue read runs between the press and the enqueue:
    // marking a scene does not remove it from the missing set, so a fresh derivation would answer
    // the same page at the cost of a second read.
    mutationFn: async (press: {
      entity: MissingEntity;
      providerSceneIds: readonly string[];
      verb: MissingBulkVerb;
    }) => {
      const { data } = await whisparrSyncMonitorMissingSelection({
        path: press.entity,
        body: { providerSceneIds: [...press.providerSceneIds], verb: press.verb },
        throwOnError: true,
      });
      return data;
    },
    meta: OWN_FEEDBACK,
    onMutate: ({ entity, providerSceneIds }) => {
      store.beginBulk(entity, runOver(providerSceneIds));
    },
    onSuccess: (answered, { entity }) => {
      settleBulk(entity, answered);
    },
    onError: (_error, { entity }) => {
      bulkFailed(entity);
    },
  });

  const everything = useMutation({
    // The ordering is left out: it decides which page a scene lands on, never whether it is in the
    // set.
    mutationFn: async (press: { entity: MissingEntity; narrowing: Narrowing }) => {
      const { data } = await whisparrSyncMonitorAllMissing({
        path: press.entity,
        query: press.narrowing,
        throwOnError: true,
      });
      return data;
    },
    meta: OWN_FEEDBACK,
    onMutate: ({ entity }) => {
      store.beginBulk(entity, RUN_OVER_EVERYTHING);
    },
    onSuccess: (answered, { entity }) => {
      settleBulk(entity, answered);
    },
    onError: (_error, { entity }) => {
      bulkFailed(entity);
    },
  });

  const tracking = useMutation({
    mutationFn: async (press: { entity: MissingEntity; mode: MissingEntryMode }) => {
      const { data } = await whisparrSyncTrackMissingEntry({
        path: press.entity,
        body: { mode: press.mode },
        throwOnError: true,
      });
      return data;
    },
    meta: OWN_FEEDBACK,
    onSuccess: (answered, { entity }) => {
      // The instance now holds the entity, so the page is read again rather than left on the reason
      // the add cleared, and so is the monitoring control in the action row: it was drawing the
      // entity as one the instance has no entry for.
      if (answered.outcome === "added") {
        void invalidateEntity(entity);
        void queryClient.invalidateQueries({
          queryKey: whisparrSyncGetMonitoringQueryKey({ path: entity }),
        });
      }
    },
  });

  // Never read on mount: the panel asks when it opens, and asks again on every open.
  const offerQuery = useQuery({
    ...whisparrSyncGetMissingEntryOfferOptions({ path: { kind, coveId } }),
    enabled: false,
  });

  const { mutate: pressCard } = cardAction;
  const monitorScene = useCallback(
    (providerSceneId: string) => {
      pressCard({ entity: { kind, coveId }, verb: "monitor", providerSceneId });
    },
    [pressCard, kind, coveId],
  );

  const searchScene = useCallback(
    (providerSceneId: string) => {
      pressCard({ entity: { kind, coveId }, verb: "search", providerSceneId });
    },
    [pressCard, kind, coveId],
  );

  const { mutate: pressSelection } = selection;
  const monitorSelection = useCallback(
    (providerSceneIds: readonly string[]) => {
      pressSelection({ entity: { kind, coveId }, providerSceneIds, verb: "monitor" });
    },
    [pressSelection, kind, coveId],
  );

  const unmonitorSelection = useCallback(
    (providerSceneIds: readonly string[]) => {
      pressSelection({ entity: { kind, coveId }, providerSceneIds, verb: "unmonitor" });
    },
    [pressSelection, kind, coveId],
  );

  const { mutate: pressEverything } = everything;
  const monitorAll = useCallback(() => {
    pressEverything({ entity: { kind, coveId }, narrowing: narrowingOf(q, filters) });
  }, [pressEverything, kind, coveId, q, filters]);

  const { refetch: refetchOffer } = offerQuery;
  const readEntryOffer = useCallback(() => {
    void refetchOffer();
  }, [refetchOffer]);

  const { mutate: pressTrack } = tracking;
  const trackEntity = useCallback(
    (mode: MissingEntryMode) => {
      pressTrack({ entity: { kind, coveId }, mode });
    },
    [pressTrack, kind, coveId],
  );

  // The same read the header's monitor control makes, so the two share one answer.
  const monitoringQuery = useQuery(whisparrSyncGetMonitoringOptions({ path: { kind, coveId } }));

  return {
    state: {
      ...presses,
      read: {
        reading: pageQuery.isFetching,
        failed: pageQuery.isError,
        hasContent: pageQuery.data !== undefined,
      },
      view: pageQuery.data ?? null,
      scope: monitoringQuery.data?.scope,
    },
    refresh,
    monitorScene,
    searchScene,
    monitorSelection,
    unmonitorSelection,
    monitorAll,
    readEntryOffer,
    entryOffer: entryOfferOf(offerQuery),
    trackEntity,
    track: trackOf(tracking),
  };
}

function entryOfferOf(query: {
  isFetching: boolean;
  isError: boolean;
  data: MissingEntryOffer | undefined;
}): EntryOfferState {
  if (query.isFetching) return { kind: "reading" };
  if (query.isError) return { kind: "failed" };
  return query.data === undefined ? { kind: "unread" } : { kind: "read", offer: query.data };
}

function trackOf(mutation: {
  isPending: boolean;
  isError: boolean;
  data: { outcome: MissingTrackOutcome } | undefined;
}): TrackState {
  if (mutation.isPending) return { kind: "inFlight" };
  if (mutation.isError) return { kind: "refused", outcome: "notStarted" };
  if (mutation.data === undefined) return { kind: "atRest" };
  const outcome = mutation.data.outcome;
  return outcome === "added" ? { kind: "added" } : { kind: "refused", outcome };
}
