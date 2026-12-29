/** Read a page at a time, because the rows of a large library do not fit in a browser tab. */
import { useCallback } from "react";
import { useInfiniteQuery } from "@tanstack/react-query";
import { errorText } from "@cove-extensions/ui-shared/extensionRequest";

import type { RenamerOptions } from "../options";
import type { ScanCursor, ScanRow, ScanRowsPage } from "../../wire";
import { renamerGetScanRows } from "../../wire";
import { walkKey, type DryRunFilter } from "./libraryScan";

interface UseScanRows {
  rows: ScanRow[];
  /** Safe to call on every scroll frame. */
  loadMore: () => void;
  loading: boolean;
  complete: boolean;
  /** Entities that the server has examined in this walk. */
  examined: number;
  /** Changes with every page, also with one that carried no rows. */
  pagesLoaded: number;
  error: string | null;
}

/** @param options the options the scan ran with */
export function useScanRows(
  options: RenamerOptions,
  enabled: boolean,
  query: string,
  bucket: DryRunFilter,
): UseScanRows {
  const walk = useInfiniteQuery({
    // The generator writes a query key only for a GET, and this is a POST.
    queryKey: ["renamer", "scan-rows", walkKey(query, bucket), options],
    enabled,
    initialPageParam: null as ScanCursor | null,
    queryFn: async ({ pageParam, signal }): Promise<ScanRowsPage> => {
      const { data } = await renamerGetScanRows({
        throwOnError: true,
        body: {
          options,
          kind: pageParam?.kind ?? null,
          afterEntityId: pageParam?.afterEntityId ?? null,
          take: null,
          query,
          bucket,
        },
        signal,
      });
      return data;
    },
    getNextPageParam: (last) => last.next,
    // The table reports the failure and offers the retry.
    retry: false,
    // The loaded rows can be a whole library, so they go when the dialog closes.
    gcTime: 0,
  });

  // `fetchNextPage` joins a request that is already running only with `cancelRefetch` off. By
  // default it aborts that request and starts again.
  const { fetchNextPage } = walk;
  const loadMore = useCallback(() => {
    void fetchNextPage({ cancelRefetch: false });
  }, [fetchNextPage]);

  const pages = walk.data?.pages;

  return {
    rows: pages?.flatMap((page) => page.rows) ?? [],
    loadMore,
    loading: walk.isFetching,
    // Before the first page there is no cursor either.
    complete: pages !== undefined && !walk.hasNextPage,
    examined: pages?.reduce((total, page) => total + page.entitiesExamined, 0) ?? 0,
    pagesLoaded: pages?.length ?? 0,
    error: walk.error === null ? null : errorText(walk.error),
  };
}
