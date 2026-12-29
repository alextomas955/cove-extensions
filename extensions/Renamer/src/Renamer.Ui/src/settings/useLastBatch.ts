import { useCallback } from "react";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { errorText, isRefusal } from "@cove-extensions/ui-shared/extensionRequest";

import { renamerGetLastBatchOptions, renamerGetLastBatchQueryKey, renamerUndo } from "../wire";
import type { LastBatchSummary } from "../wire";
import {
  buildUndoFeedback,
  buildUndoRefused,
  buildUndoUnconfirmed,
  type UndoFeedback,
} from "./undoMessages";

export const LAST_BATCH_KEY = renamerGetLastBatchQueryKey();

interface LastBatch {
  summary: LastBatchSummary | null;
  /** The moment at which the batch is judged expired or not. */
  loadedAtMs: number;
  loading: boolean;
  error: string | null;
  reload: () => void;
  /** Never rejects: every outcome has a sentence. */
  undo: () => Promise<UndoFeedback>;
}

export function useLastBatch(): LastBatch {
  const queryClient = useQueryClient();

  const query = useQuery({
    ...renamerGetLastBatchOptions(),
    // Cove keeps a query fresh for thirty seconds. "Rename selected" and auto-rename run outside
    // this page and cannot invalidate it, so each mount and window focus reads again.
    staleTime: 0,
  });

  const undo = useCallback(async (): Promise<UndoFeedback> => {
    try {
      const { data } = await renamerUndo({ throwOnError: true });
      return buildUndoFeedback(data);
    } catch (err) {
      // A refusal moved nothing. After any other failure, such as a 500 part way through, some
      // files may already be back.
      return isRefusal(err)
        ? buildUndoRefused(errorText(err))
        : buildUndoUnconfirmed(errorText(err));
    } finally {
      // Awaited, so that the sentence and the line below it describe the same moment.
      await queryClient.invalidateQueries({ queryKey: LAST_BATCH_KEY });
    }
  }, [queryClient]);

  return {
    summary: query.data ?? null,
    loadedAtMs: query.dataUpdatedAt,
    loading: query.isPending,
    error: query.error === null ? null : errorText(query.error),
    reload: () => void query.refetch(),
    undo,
  };
}
