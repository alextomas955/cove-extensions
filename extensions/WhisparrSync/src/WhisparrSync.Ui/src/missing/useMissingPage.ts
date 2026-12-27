/** The page of an entity's missing scenes, and when it is read again. */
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
import {
  ARRIVAL_REREAD_MS,
  keepsRereading,
  type ArrivalWatch,
  type EntityCatalogueReading,
} from "./catalogueGapLogic";
import type { MissingEvent } from "./missingPressLogic";
import { narrowingQuery, type MissingView } from "./missingUrlLogic";

export interface PageRead {
  readonly read: AsyncRead;
  /** The last read failed because Cove refused the caller, which a new read would meet again. */
  readonly readRefused: boolean;
  /** Null before any read has answered. */
  readonly page: MissingPageView | null;
  /** The page on screen answered an earlier view, and the page for the current one is still read. */
  readonly pageIsOutgoing: boolean;
  /** What the entity's monitoring read answered, or undefined before it has. */
  readonly entity: (EntityCatalogueReading & Pick<EntityMonitoringView, "source">) | undefined;
  /** Reads the current view again, keeping whatever is on screen while it runs. */
  readonly refresh: () => void;
}

/** Has every page and every narrowing of the entity read again, once it is on screen. */
export function useMarkPagesStale(kind: WhisparrEntityKind, coveId: number): () => void {
  const queryClient = useQueryClient();
  return useCallback(() => {
    void queryClient.invalidateQueries({
      queryKey: whisparrSyncGetMissingPageQueryKey({ path: { kind, coveId } }),
    });
  }, [queryClient, kind, coveId]);
}

/**
 * @param arrival how Whisparr's count moved over the reads so far
 * @param held whether a run is under way or states why it did not start. A page that lands takes
 *   that sentence away, so none is read on the interval until then
 */
export function useMissingPage(
  kind: WhisparrEntityKind,
  coveId: number,
  { page, perPage, sort, q, filters }: MissingView,
  arrival: ArrivalWatch | null,
  held: boolean,
  dispatch: Dispatch<MissingEvent>,
): PageRead {
  const queryClient = useQueryClient();

  // The same read the header's monitor control makes, so the two share one answer.
  const { data: entity } = useQuery({
    ...whisparrSyncGetMonitoringOptions({ path: { kind, coveId } }),
    retry: retryUnlessRefused,
  });

  // The server holds the instance's catalogue between page reads. Refresh is the one read that asks
  // it to read the instance again. Its request for a fresh read stands until a read answers, so the
  // retry of a failed Refresh asks Whisparr again instead of answering from the held copy.
  const freshNext = useRef(false);
  // Whether the page on screen is being read again on the interval below, as last worked out.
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
    // A page that lands takes away why a run did not start, so a read on window focus would remove
    // a sentence the reader has not yet read.
    refetchOnWindowFocus: false,
    retry: retryUnlessRefused,
    // Read again while Whisparr may still be adding the entity's scenes, so the list grows without a
    // Refresh. While this runs, every read of the page on screen asks the instance again: the held
    // copy would answer the same count until it expired, and the count would look settled. A page
    // not yet read is not covered, so a page turn still answers from the held copy.
    refetchInterval: ({ state: { data: shown } }) => {
      rereading.current = shown !== undefined && !held && keepsRereading(shown, entity, arrival);
      return rereading.current ? ARRIVAL_REREAD_MS : false;
    },
  });
  const { data: landed, isPlaceholderData, dataUpdatedAt, refetch } = query;

  useEffect(() => {
    if (landed === undefined || isPlaceholderData) return;
    dispatch({ type: "landed", page: landed, readAt: dataUpdatedAt });
  }, [dispatch, landed, isPlaceholderData, dataUpdatedAt]);

  // Monitoring the entity from the header asks Whisparr for its scenes too. A monitoring read that
  // failed answers neither true nor false, so it asks for nothing.
  const readsCatalogue = entity?.readsCatalogue;
  const wasNotAsked = useRef(false);
  useEffect(() => {
    if (readsCatalogue === true && wasNotAsked.current) {
      dispatch({ type: "scenesAsked", at: Date.now() });
    }
    if (typeof readsCatalogue === "boolean") wasNotAsked.current = !readsCatalogue;
  }, [dispatch, readsCatalogue]);

  // The entity was added in Whisparr itself after the page was read. Monitoring is read again when
  // the window regains focus and the page is not, and this state offers no Refresh.
  const addedElsewhere = entity?.present === true && landed?.refusal === "entityNotInWhisparr";
  useEffect(() => {
    if (!addedElsewhere) return;
    freshNext.current = true;
    void refetch();
  }, [addedElsewhere, refetch]);

  // The setup reading and the entity's monitoring are read again too: after Whisparr comes back,
  // both still hold the answers from while it was down.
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
