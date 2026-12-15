/** The import banner's data layer: the only place that reads the refusals outstanding. */
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";

import {
  whisparrSyncDismissImportBannerMutation,
  whisparrSyncGetImportBannerOptions,
  whisparrSyncGetImportBannerQueryKey,
  whisparrSyncRetryImportMutation,
  type ImportBannerView,
  type ImportRetryRequest,
} from "../wire";
import { asyncReadOf, type AsyncRead } from "../common/ui/asyncRegionLogic";

export interface ImportBannerRead {
  readonly read: AsyncRead;
  /** Null before any read has answered, so "nothing has answered yet" is not "nothing is wrong". */
  readonly view: ImportBannerView | null;
  /** Clears what the block lists. A failure is reported by the host. */
  readonly dismiss: () => void;
  readonly dismissing: boolean;
  /** Runs the import again for one listed file. A failure is reported by the host. */
  readonly retry: (target: ImportRetryRequest) => void;
  /** The file whose import is running again, or null. */
  readonly retrying: ImportRetryRequest | null;
  /** The file the last run refused again, or null. It may now be listed on another line. */
  readonly refusedAgain: ImportRetryRequest | null;
}

export function useImportBanner(): ImportBannerRead {
  const queryClient = useQueryClient();
  const query = useQuery(whisparrSyncGetImportBannerOptions());
  const clearing = useMutation({
    ...whisparrSyncDismissImportBannerMutation(),
    onSuccess: (cleared) => {
      queryClient.setQueryData(whisparrSyncGetImportBannerQueryKey(), cleared);
    },
  });
  const retrying = useMutation({
    ...whisparrSyncRetryImportMutation(),
    onSuccess: (result) => {
      queryClient.setQueryData(whisparrSyncGetImportBannerQueryKey(), result.banner);
    },
  });
  return {
    // A failed re-read keeps the earlier answer. Dropping it would take a standing problem off the
    // screen.
    read: asyncReadOf(query),
    view: query.data ?? null,
    dismiss: () => {
      if (!clearing.isPending) clearing.mutate({});
    },
    dismissing: clearing.isPending,
    retry: (target) => {
      if (!retrying.isPending) retrying.mutate({ body: target });
    },
    retrying: retrying.isPending ? retrying.variables.body : null,
    refusedAgain: retrying.data?.outcome === "refused" ? (retrying.variables?.body ?? null) : null,
  };
}
