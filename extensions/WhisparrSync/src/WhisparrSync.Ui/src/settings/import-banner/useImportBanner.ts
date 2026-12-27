/** The import banner's data layer: the only place that reads the refusals outstanding. */
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";

import {
  whisparrSyncDismissImportBannerMutation,
  whisparrSyncGetImportBannerOptions,
  whisparrSyncGetImportBannerQueryKey,
  whisparrSyncRetryImportMutation,
  type ImportRetryRequest,
} from "../../wire";
import { OWN_FEEDBACK } from "../../common/lib/ownFeedback";
import { pressOf } from "../../common/lib/pressLogic";
import { asyncReadOf } from "../../common/ui/asyncRegionLogic";

export function useImportBanner() {
  const queryClient = useQueryClient();
  const query = useQuery(whisparrSyncGetImportBannerOptions());
  const clearing = useMutation({
    ...whisparrSyncDismissImportBannerMutation(),
    meta: OWN_FEEDBACK,
    onSuccess: (cleared) => {
      queryClient.setQueryData(whisparrSyncGetImportBannerQueryKey(), cleared);
    },
  });
  const retrying = useMutation({
    ...whisparrSyncRetryImportMutation(),
    meta: OWN_FEEDBACK,
    onSuccess: (result) => {
      queryClient.setQueryData(whisparrSyncGetImportBannerQueryKey(), result.banner);
    },
  });
  return {
    // A failed re-read keeps the earlier answer. Dropping it would take a standing problem off the
    // screen.
    read: asyncReadOf(query),
    /** Null before any read has answered, so "nothing has answered yet" is not "nothing is wrong". */
    view: query.data ?? null,
    readAgain: () => {
      void query.refetch();
    },
    dismissPress: pressOf(clearing),
    /** Clears what the banner lists. A problem recorded since it was read stays. */
    dismiss: () => {
      if (!clearing.isPending && query.data) clearing.mutate({ body: query.data });
    },
    retryPress: pressOf(retrying),
    /** Runs the import again for one listed file. */
    retry: (target: ImportRetryRequest) => {
      if (retrying.isPending) return;
      // The card states the answer to the latest press.
      if (clearing.isError) clearing.reset();
      retrying.mutate({ body: target });
    },
  };
}
