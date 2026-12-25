/** The import banner's data layer: the only place that reads the refusals outstanding. */
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";

import {
  whisparrSyncDismissImportBannerMutation,
  whisparrSyncGetImportBannerOptions,
  whisparrSyncGetImportBannerQueryKey,
  whisparrSyncRetryImportMutation,
  type ImportBannerView,
  type ImportRetryOutcome,
  type ImportRetryRequest,
  type ImportRetryResult,
} from "../wire";
import { OWN_FEEDBACK } from "../common/lib/ownFeedback";
import { asyncReadOf, type AsyncRead } from "../common/ui/asyncRegionLogic";

export interface ImportBannerRead {
  readonly read: AsyncRead;
  /** Null before any read has answered, so "nothing has answered yet" is not "nothing is wrong". */
  readonly view: ImportBannerView | null;
  /** Reads the block again. */
  readonly reread: () => void;
  /** Clears what the block lists. A problem recorded since it was read stays. */
  readonly dismiss: () => void;
  readonly dismissing: boolean;
  /** Whether the last dismiss did not reach Cove. */
  readonly dismissFailed: boolean;
  /** Runs the import again for one listed file. */
  readonly retry: (target: ImportRetryRequest) => void;
  /** The file whose import is running again, or null. */
  readonly retrying: ImportRetryRequest | null;
  /** The file whose last run again did not reach Cove, or null. */
  readonly retryFailed: string | null;
  /**
   * The file the last run did not take in, and whether it was held rather than refused, or null.
   * A refused file may now be listed under another reason.
   */
  readonly notTakenAgain: NotTakenAgain | null;
  /** The file the last run took in, or null. */
  readonly takenIn: string | null;
  /** The file that was not run again because the list no longer has it, or null. */
  readonly noLongerListed: string | null;
}

export interface NotTakenAgain {
  readonly path: string;
  readonly held: boolean;
}

function takenIn(
  outcome: ImportRetryOutcome | undefined,
  target: ImportRetryRequest | undefined,
): string | null {
  return target !== undefined && outcome === "inLibrary" ? target.path : null;
}

function notTakenAgain(
  outcome: ImportRetryOutcome | undefined,
  target: ImportRetryRequest | undefined,
): NotTakenAgain | null {
  if (target === undefined || (outcome !== "refused" && outcome !== "held")) return null;
  return { path: target.path, held: outcome === "held" };
}

// A file still listed says in its own row why it cannot be tried again. The list on screen is asked
// too, because the file can be listed again after the answer.
function noLongerListed(
  result: ImportRetryResult | undefined,
  target: ImportRetryRequest | undefined,
  shown: ImportBannerView | undefined,
): string | null {
  if (target === undefined || result?.outcome !== "notRetryable") return null;
  const listed = [result.banner, shown].some((banner) =>
    banner?.roots.some(({ newestPaths }) => newestPaths.some(({ path }) => path === target.path)),
  );
  return listed ? null : target.path;
}

export function useImportBanner(): ImportBannerRead {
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
    view: query.data ?? null,
    reread: () => {
      void query.refetch();
    },
    dismiss: () => {
      if (!clearing.isPending && query.data) clearing.mutate({ body: query.data });
    },
    dismissing: clearing.isPending,
    dismissFailed: clearing.isError,
    retry: (target) => {
      if (retrying.isPending) return;
      // The card states the answer to the latest press.
      if (clearing.isError) clearing.reset();
      retrying.mutate({ body: target });
    },
    retrying: retrying.isPending ? retrying.variables.body : null,
    retryFailed: retrying.isError ? retrying.variables.body.path : null,
    notTakenAgain: notTakenAgain(retrying.data?.outcome, retrying.variables?.body),
    takenIn: takenIn(retrying.data?.outcome, retrying.variables?.body),
    noLongerListed: noLongerListed(retrying.data, retrying.variables?.body, query.data),
  };
}
