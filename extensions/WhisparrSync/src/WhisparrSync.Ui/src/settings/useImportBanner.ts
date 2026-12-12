/** The import banner's data layer: the only place that reads the refusals outstanding. */
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";

import {
  whisparrSyncDismissImportBannerMutation,
  whisparrSyncGetImportBannerOptions,
  whisparrSyncGetImportBannerQueryKey,
  type ImportBannerView,
} from "../wire";
import { asyncReadOf, type AsyncRead } from "../common/ui/asyncRegionLogic";

export interface ImportBannerRead {
  readonly read: AsyncRead;
  /** Null before any read has answered, so "nothing has answered yet" is not "nothing is wrong". */
  readonly view: ImportBannerView | null;
  /** Clears what the block lists. A failure is reported by the host. */
  readonly dismiss: () => void;
  readonly dismissing: boolean;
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
  return {
    // A failed re-read keeps the earlier answer. Dropping it would take a standing problem off the
    // screen.
    read: asyncReadOf(query),
    view: query.data ?? null,
    dismiss: () => {
      if (!clearing.isPending) clearing.mutate({});
    },
    dismissing: clearing.isPending,
  };
}
