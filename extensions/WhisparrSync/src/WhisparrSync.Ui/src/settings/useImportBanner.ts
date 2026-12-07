/** The import banner's data layer: the only place that reads the refusals outstanding. */
import { useQuery } from "@tanstack/react-query";

import { whisparrSyncGetImportBannerOptions, type ImportBannerView } from "../wire";
import type { AsyncRead } from "../common/ui/asyncRegionLogic";

export interface ImportBannerRead {
  readonly read: AsyncRead;
  /** Null before any read has answered, so "nothing has answered yet" is not "nothing is wrong". */
  readonly view: ImportBannerView | null;
}

export function useImportBanner(): ImportBannerRead {
  const query = useQuery(whisparrSyncGetImportBannerOptions());
  return {
    // A failed re-read keeps the earlier answer. Dropping it would take a standing problem off the
    // screen.
    read: {
      reading: query.isFetching,
      failed: query.isError,
      hasContent: query.data !== undefined,
    },
    view: query.data ?? null,
  };
}
