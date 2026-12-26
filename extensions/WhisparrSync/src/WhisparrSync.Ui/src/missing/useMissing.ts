/** One entity's catalogue data layer: the only place that reads a page of what is missing. */
import { useCallback, useEffect, useRef, useState, useSyncExternalStore } from "react";
import { keepPreviousData, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import {
  whisparrSyncGetJobStatus,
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
  whisparrSyncUnmonitorAllMissing,
  whisparrSyncUnmonitorMissingScene,
  type MissingBulkEnqueued,
  type MissingBulkVerb,
  type MissingEntryMode,
  type MissingEntryOffer,
  type MissingPageView,
  type MissingTrackOutcome,
  type MissingTrackResult,
  type WhisparrEntityKind,
} from "../wire";
import { OWN_FEEDBACK } from "../common/lib/ownFeedback";
import { whenRunEnds } from "../common/lib/runCompletion";
import { unfinishedRunReport, type RunReport } from "../common/lib/runReport";
import { useRereadSetupOnRefusal, useSetupReadAgain } from "../common/lib/useSetupReadiness";
import { isPermissionRefusal, retryUnlessRefused } from "../common/lib/wireErrors";
import { asyncReadOf, type AsyncRead } from "../common/ui/asyncRegionLogic";
import { RUN_DID_NOT_FINISH, RUN_IS_RUNNING, RUN_IS_WAITING } from "../common/ui/copy";
import { selectionRefusalSentence } from "../common/ui/selectionChoice";
import {
  ARRIVAL_REREAD_MS,
  keepsRereading,
  type EntityCatalogueReading,
} from "./missingIngestLogic";
import { runOver, runOverEverything, type RunNarrowing } from "./missingRunLogic";
import type { CardVerb } from "./missingCardLogic";
import { selectionOutcomeIn } from "./missingSelectionLogic";
import { encodeFilters, type MissingView } from "./missingUrlLogic";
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
export type TrackState =
  | { readonly kind: "atRest" }
  | { readonly kind: "inFlight" }
  | { readonly kind: "added" }
  | {
      readonly kind: "refused";
      readonly outcome: MissingTrackOutcome;
      /** The library path the refusal names, or null where it names none. */
      readonly libraryPath: string | null;
    };

/** What the read of how the entity can be added is doing. */
export type EntryOfferState =
  | { readonly kind: "unread" }
  | { readonly kind: "reading" }
  | { readonly kind: "read"; readonly offer: MissingEntryOffer }
  | { readonly kind: "failed" };

export interface MissingState extends MissingPresses {
  readonly read: AsyncRead;
  /** The last read failed because Cove refused the caller, which a new read would meet again. */
  readonly readRefused: boolean;
  /** Null before any read has answered. */
  readonly view: MissingPageView | null;
  /** The page on screen answered an earlier view, and the page for the current one is still read. */
  readonly pageIsOutgoing: boolean;
  /** What the entity's monitoring read answered, or undefined before it has. */
  readonly entity: EntityCatalogueReading | undefined;
}

export interface Missing {
  readonly state: MissingState;
  /** Reads the current view again, keeping whatever is on screen while it runs. */
  readonly refresh: () => void;
  /**
   * Presses one card's verb. `monitor` marks the scene wanted in Whisparr and acquires nothing;
   * `unmonitor` stops Whisparr wanting it; `search` asks Whisparr to look for it, the one verb on
   * this surface that downloads.
   */
  readonly pressCard: (verb: CardVerb, providerSceneId: string) => void;
  /**
   * Monitors, stops monitoring or searches for the ticked scenes, as one background run. The first
   * two acquire nothing, and `unmonitor` retracts nothing already downloaded: what it changes is
   * whether the instance goes on looking. `search` sends one search naming every ticked scene
   * Whisparr has an entry for, which downloads what it finds.
   */
  readonly pressSelection: (verb: MissingBulkVerb, providerSceneIds: readonly string[]) => void;
  /**
   * Monitors or unmonitors everything the current narrowing covers, as one background run. It
   * sends no scene identifiers; the server re-derives the set from the search and the facets in
   * force.
   */
  readonly markAll: (verb: MarkAllVerb) => void;

  /**
   * Reads which ways the connected instance can be asked to add the entity, and clears what the
   * last add answered so its refusal does not stand beside the panel.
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

// The narrowing the page read and the whole-list runs send, so the set the server derives is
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

// The verbs are separate routes rather than one route taking a flag, so which of them can
// make an instance download is a fact about the address.
type MarkAllVerb = "monitor" | "unmonitor";

const MARK_ALL_VERBS = {
  monitor: whisparrSyncMonitorAllMissing,
  unmonitor: whisparrSyncUnmonitorAllMissing,
} satisfies Record<MarkAllVerb, unknown>;

const CARD_VERBS = {
  monitor: whisparrSyncMonitorMissingScene,
  unmonitor: whisparrSyncUnmonitorMissingScene,
  search: whisparrSyncSearchMissingScene,
} satisfies Record<CardVerb, unknown>;

export function useMissing(kind: WhisparrEntityKind, coveId: number, view: MissingView): Missing {
  const queryClient = useQueryClient();

  // One store per page lifetime. A lazy useState initializer rather than a useMemo, because a memo
  // is a cache React may legitimately discard.
  const [store] = useState<MissingStore>(() => createMissingStore());
  const presses = useSyncExternalStore(store.subscribe, store.getSnapshot);

  const { page, perPage, sort, q } = view;
  const filters = encodeFilters(view.filters);

  // The same read the header's monitor control makes, so the two share one answer.
  const monitoringQuery = useQuery({
    ...whisparrSyncGetMonitoringOptions({ path: { kind, coveId } }),
    retry: retryUnlessRefused,
  });
  const entity = monitoringQuery.data;

  // The server holds the instance's catalogue between page reads. Refresh is the one read that asks
  // it to read the instance again. Its request for a fresh read stands until a read answers, so the
  // retry of a failed Refresh asks Whisparr again instead of answering from the held copy.
  const freshNext = useRef(false);
  // Whether the page on screen is being read again on the interval below, as last worked out.
  const rereading = useRef(false);
  const pageOptions = whisparrSyncGetMissingPageOptions({
    path: { kind, coveId },
    query: { page, perPage, ...(sort === null ? {} : { sort }), ...narrowingOf(q, filters) },
  });

  const pageQuery = useQuery({
    ...pageOptions,
    queryFn: async ({ queryKey, signal }) => {
      const fresh = freshNext.current || rereading.current;
      const [asked] = queryKey;
      const { data } = await whisparrSyncGetMissingPage({
        ...asked,
        query: fresh ? { ...asked.query, fresh } : asked.query,
        signal,
        throwOnError: true,
      });
      freshNext.current = false;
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
    retry: retryUnlessRefused,
    // Read again while Whisparr may still be adding the entity's scenes, so the list grows without a
    // Refresh. While this runs, every read of the page on screen asks the instance again: the held
    // copy would answer the same count until it expired, and the count would look settled. A page
    // not yet read is not covered, so a page turn still answers from the held copy. Held back while
    // the selection states an outcome, which a landed read would wipe.
    refetchInterval: (query) => {
      const shown = query.state.data;
      rereading.current =
        shown !== undefined &&
        presses.bulk.kind === "atRest" &&
        keepsRereading(shown, entity, presses.arrival);
      return rereading.current ? ARRIVAL_REREAD_MS : false;
    },
  });

  useEffect(() => {
    store.mounted({ kind, coveId });
  }, [store, kind, coveId]);

  // Monitoring the entity from the header asks Whisparr for its scenes too. A monitoring read that
  // failed answers neither true nor false, so it asks for nothing.
  const readsCatalogue = entity?.readsCatalogue;
  const lastNotAsked = useRef<MissingEntity | null>(null);
  useEffect(() => {
    if (readsCatalogue === false) {
      lastNotAsked.current = { kind, coveId };
    } else if (readsCatalogue === true) {
      if (lastNotAsked.current?.kind === kind && lastNotAsked.current.coveId === coveId) {
        store.arrivalRestarted({ kind, coveId });
      }
      lastNotAsked.current = null;
    }
  }, [readsCatalogue, store, kind, coveId]);

  const { data: landedPage, isPlaceholderData, dataUpdatedAt } = pageQuery;
  useEffect(() => {
    if (landedPage === undefined || isPlaceholderData) return;
    store.landed({ kind, coveId }, landedPage, dataUpdatedAt);
  }, [store, kind, coveId, landedPage, isPlaceholderData, dataUpdatedAt]);

  // The setup reading and the entity's monitoring are read again too: after Whisparr comes back,
  // both still hold the answers from while it was down.
  const { refetch: refetchPage } = pageQuery;
  const setupAgain = useSetupReadAgain();
  const { readAgain: readSetupAgain } = setupAgain;
  const refresh = useCallback(() => {
    freshNext.current = true;
    readSetupAgain(() => {
      void refetchPage();
      void queryClient.invalidateQueries({
        queryKey: whisparrSyncGetMonitoringQueryKey({ path: { kind, coveId } }),
      });
    });
  }, [readSetupAgain, refetchPage, queryClient, kind, coveId]);

  // The entity was added in Whisparr itself after the page was read. Monitoring is read again when
  // the window regains focus and the page is not, and this state offers no Refresh.
  const addedElsewhere = entity?.present === true && landedPage?.refusal === "entityNotInWhisparr";
  useEffect(() => {
    if (!addedElsewhere) return;
    freshNext.current = true;
    void refetchPage();
  }, [addedElsewhere, refetchPage]);

  // Every page and every narrowing of the entity, so a page the reader returns to is read again.
  const invalidateEntity = useCallback(
    (entity: MissingEntity) =>
      queryClient.invalidateQueries({
        queryKey: whisparrSyncGetMissingPageQueryKey({ path: entity }),
      }),
    [queryClient],
  );

  const rereadSetup = useRereadSetupOnRefusal();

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
      store.cardActionSettled(entity, providerSceneId, answered);

      // The pill holds what the press answered until this read lands, and then follows the read:
      // what the instance holds is its own to state, not the press's to claim. A search that found
      // no entry means the list is out of date, and the server has dropped its held copy.
      if (answered.refusal === "none" || answered.refusal === "whisparrHasNoEntryForScene") {
        void invalidateEntity(entity);
      }
    },
    onError: (error, { entity, providerSceneId }) => {
      rereadSetup(error);
      store.cardActionFailed(entity, providerSceneId);
    },
  });

  // Only a run that started has an end to wait for. A refusal names no job, and waiting on one
  // would put the selection back at rest and wipe the reason the press just stated.
  const settleBulk = (entity: MissingEntity, answered: MissingBulkEnqueued) => {
    const outcome = selectionOutcomeIn(answered);
    store.bulkSettled(entity, outcome);
    if (outcome.kind !== "started") return;
    const { jobId } = outcome;

    // The run marks scenes one at a time, so the pills it changes are read again once it has
    // stopped rather than painted from what was asked for. Until then the cards it covers say they
    // are being worked through.
    void whenRunEnds(jobId)
      .then(() => runReportOf(jobId))
      .then((report) => {
        void invalidateEntity(entity);
        store.runEnded(entity, jobId, report);
      });
  };

  const bulkFailed = (entity: MissingEntity, error: unknown) => {
    store.bulkSettled(entity, { kind: "refused", sentence: selectionRefusalSentence(error) });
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
    onError: (error, { entity }) => {
      rereadSetup(error);
      bulkFailed(entity, error);
    },
  });

  const everything = useMutation({
    // The ordering is left out: it decides which page a scene lands on, never whether it is in the
    // set.
    mutationFn: async (press: {
      entity: MissingEntity;
      narrowing: RunNarrowing;
      verb: MarkAllVerb;
    }) => {
      const { data } = await MARK_ALL_VERBS[press.verb]({
        path: press.entity,
        query: narrowingOf(press.narrowing.q, encodeFilters(press.narrowing.filters)),
        throwOnError: true,
      });
      return data;
    },
    meta: OWN_FEEDBACK,
    onMutate: ({ entity, narrowing }) => {
      store.beginBulk(entity, runOverEverything(narrowing));
    },
    onSuccess: (answered, { entity }) => {
      settleBulk(entity, answered);
    },
    onError: (error, { entity }) => {
      rereadSetup(error);
      bulkFailed(entity, error);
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
    onSuccess: async (answered, { entity }) => {
      // The instance now holds the entity, so the page is read again rather than left on the reason
      // the add cleared, and so is the monitoring control in the action row: it was drawing the
      // entity as one the instance has no entry for. An add that was not confirmed may have taken.
      if (answered.outcome === "added" || answered.outcome === "notConfirmed") {
        store.arrivalRestarted(entity);
        void invalidateEntity(entity);
        // Awaited, so the add stays in flight until the entity no longer reads as one to add.
        await queryClient.invalidateQueries({
          queryKey: whisparrSyncGetMonitoringQueryKey({ path: entity }),
        });
      }
    },
    onError: rereadSetup,
  });

  // Never read on mount: the panel asks when it opens, and asks again on every open.
  const offerQuery = useQuery({
    ...whisparrSyncGetMissingEntryOfferOptions({ path: { kind, coveId } }),
    enabled: false,
  });

  const { mutate: mutateCard } = cardAction;
  const pressCard = useCallback(
    (verb: CardVerb, providerSceneId: string) => {
      mutateCard({ entity: { kind, coveId }, verb, providerSceneId });
    },
    [mutateCard, kind, coveId],
  );

  const { mutate: mutateSelection } = selection;
  const pressSelection = useCallback(
    (verb: MissingBulkVerb, providerSceneIds: readonly string[]) => {
      mutateSelection({ entity: { kind, coveId }, providerSceneIds, verb });
    },
    [mutateSelection, kind, coveId],
  );

  const { mutate: pressEverything } = everything;
  const markAll = useCallback(
    (verb: MarkAllVerb) => {
      pressEverything({
        entity: { kind, coveId },
        narrowing: { q, filters: view.filters },
        verb,
      });
    },
    [pressEverything, kind, coveId, q, view.filters],
  );

  const { refetch: refetchOffer } = offerQuery;
  const { mutate: pressTrack, reset: resetTrack } = tracking;
  const readEntryOffer = useCallback(() => {
    resetTrack();
    void refetchOffer();
  }, [refetchOffer, resetTrack]);

  const trackEntity = useCallback(
    (mode: MissingEntryMode) => {
      pressTrack({ entity: { kind, coveId }, mode });
    },
    [pressTrack, kind, coveId],
  );

  return {
    state: {
      ...presses,
      read: { ...asyncReadOf(pageQuery), reading: pageQuery.isFetching || setupAgain.pending },
      readRefused: isPermissionRefusal(pageQuery.error),
      view: pageQuery.data ?? null,
      pageIsOutgoing: isPlaceholderData,
      entity,
    },
    refresh,
    pressCard,
    pressSelection,
    markAll,
    readEntryOffer,
    entryOffer: entryOfferOf(offerQuery),
    trackEntity,
    track: trackOf(tracking),
  };
}

// The wait reports neither how the run ended nor that it gave up on a run Cove did not answer for, so
// the status is read once more. Null only for a run that changed every scene.
async function runReportOf(jobId: string): Promise<RunReport | null> {
  try {
    const { data } = await whisparrSyncGetJobStatus({ path: { jobId }, throwOnError: true });
    switch (data.status) {
      case "pending":
        return { tone: "info", line: RUN_IS_WAITING };
      case "running":
        return { tone: "info", line: RUN_IS_RUNNING };
      default:
        return unfinishedRunReport(data);
    }
  } catch {
    return { tone: "problem", line: RUN_DID_NOT_FINISH };
  }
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
  data: MissingTrackResult | undefined;
}): TrackState {
  if (mutation.isPending) return { kind: "inFlight" };
  if (mutation.isError) return { kind: "refused", outcome: "notStarted", libraryPath: null };
  if (mutation.data === undefined) return { kind: "atRest" };
  const { outcome, libraryPath = null } = mutation.data;
  return outcome === "added" ? { kind: "added" } : { kind: "refused", outcome, libraryPath };
}
