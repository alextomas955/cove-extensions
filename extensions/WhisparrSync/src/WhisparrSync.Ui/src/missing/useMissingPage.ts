import { useCallback, useEffect, useRef, type Dispatch } from "react";
import { keepPreviousData, useQuery, useQueryClient } from "@tanstack/react-query";

import {
  whisparrSyncGetMissingPage,
  whisparrSyncGetMissingPageOptions,
  whisparrSyncGetMissingPageQueryKey,
  whisparrSyncGetMonitoringOptions,
  whisparrSyncGetMonitoringQueryKey,
  type EntityMonitoringView,
  type MissingPageView,
  type WhisparrEntityKind,
} from "../wire";
import { useSetupReadAgain } from "../common/lib/useSetup";
import { isPermissionRefusal, retryUnlessRefused } from "../common/lib/wireErrors";
import { asyncReadOf, type AsyncRead } from "../common/ui/asyncRegionLogic";
import { REREAD_MS, keepsRereading, type EntityCatalogueReading } from "./catalogueGapLogic";
import { followsDownloads, type MissingEvent, type MissingPresses } from "./missingPressLogic";
import { narrowingQuery, type MissingView } from "./missingUrlLogic";

export interface PageRead {
  readonly read: AsyncRead;
  /** A new read would be refused again. */
  readonly readRefused: boolean;
  readonly page: MissingPageView | null;
  /**
   * The page on screen answered an earlier view, and the page for the current one is still read.
   */
  readonly pageIsOutgoing: boolean;
  /** Undefined before the monitoring read answered. */
  readonly entity: (EntityCatalogueReading & Pick<EntityMonitoringView, "source">) | undefined;
  /** Keeps whatever is on screen while the read runs. */
  readonly refresh: () => void;
}

/** Reads every page and every narrowing of the entity again, once it is on screen. */
export function useMarkPagesStale(kind: WhisparrEntityKind, coveId: number): () => void {
  const queryClient = useQueryClient();
  return useCallback(() => {
    void queryClient.invalidateQueries({
      queryKey: whisparrSyncGetMissingPageQueryKey({ path: { kind, coveId } }),
    });
  }, [queryClient, kind, coveId]);
}

/** A release that waits out a delay can start by itself, minutes or days later. */
const REREAD_DELAYED_MS = 60_000;

/**
 * @param held whether a run is under way or states why it did not start. A page that lands takes
 * that sentence away, so none is read on the interval until then
 */
export function useMissingPage(
  kind: WhisparrEntityKind,
  coveId: number,
  { page, perPage, sort, q, filters }: MissingView,
  presses: MissingPresses,
  held: boolean,
  dispatch: Dispatch<MissingEvent>,
): PageRead {
  const queryClient = useQueryClient();

  // The same read the header's monitor control makes, so the two share one answer.
  const { data: entity } = useQuery({
    ...whisparrSyncGetMonitoringOptions({ path: { kind, coveId } }),
    retry: retryUnlessRefused,
  });

  // The server holds Whisparr's catalogue between page reads, and Refresh asks it to read Whisparr
  // again. The request stands until a read answers, so a retry does not answer from the held copy.
  const freshNext = useRef(false);
  const rereading = useRef(false);

  const query = useQuery({
    ...whisparrSyncGetMissingPageOptions({
      path: { kind, coveId },
      query: {
        page,
        perPage,
        ...(sort === null ? {} : { sort }),
        ...narrowingQuery({ q, filters }),
      },
    }),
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
    placeholderData: keepPreviousData,
    // A page that lands takes away why a run did not start, which the user may not have read yet.
    refetchOnWindowFocus: false,
    retry: retryUnlessRefused,
    // While scenes arrive, every read on this interval asks Whisparr for its list again: the held
    // copy would answer the same count until it expired, and the count would look settled. A page
    // turn, and a read that follows a search or a download, answer from the held copy. The interval
    // rests while the page is hidden.
    refetchInterval: ({ state: { data: shown } }) => {
      const readsByItself = shown !== undefined && !held;
      rereading.current = readsByItself && keepsRereading(shown, entity, presses.arrival);
      const follows = readsByItself && followsDownloads(presses, Date.now());
      if (rereading.current || follows) return REREAD_MS;
      return readsByItself && presses.delayed.length > 0 ? REREAD_DELAYED_MS : false;
    },
  });
  const { data: landed, isPlaceholderData, dataUpdatedAt, refetch } = query;

  useEffect(() => {
    if (landed === undefined || isPlaceholderData) return;
    dispatch({ type: "landed", page: landed, readAt: dataUpdatedAt });
  }, [dispatch, landed, isPlaceholderData, dataUpdatedAt]);

  // Monitoring the entity from the header asks Whisparr for its scenes too. A failed monitoring
  // read answers neither true nor false.
  const readsCatalogue = entity?.readsCatalogue;
  const wasNotAsked = useRef(false);
  useEffect(() => {
    if (readsCatalogue === true && wasNotAsked.current) {
      dispatch({ type: "scenesAsked", at: Date.now() });
    }
    if (typeof readsCatalogue === "boolean") wasNotAsked.current = !readsCatalogue;
  }, [dispatch, readsCatalogue]);

  // The entity was added in Whisparr itself after the page was read, and this state offers no
  // Refresh.
  const addedElsewhere = entity?.present === true && landed?.refusal === "entityNotInWhisparr";
  useEffect(() => {
    if (!addedElsewhere) return;
    freshNext.current = true;
    void refetch();
  }, [addedElsewhere, refetch]);

  // After Whisparr comes back, the setup reading and the entity's monitoring still hold the answers
  // from while it was down.
  const setupAgain = useSetupReadAgain();
  const refresh = () => {
    freshNext.current = true;
    setupAgain.readAgain(() => {
      void refetch();
      void queryClient.invalidateQueries({
        queryKey: whisparrSyncGetMonitoringQueryKey({ path: { kind, coveId } }),
      });
    });
  };

  return {
    read: { ...asyncReadOf(query), reading: query.isFetching || setupAgain.pending },
    readRefused: isPermissionRefusal(query.error),
    page: landed ?? null,
    pageIsOutgoing: isPlaceholderData,
    entity,
    refresh,
  };
}
