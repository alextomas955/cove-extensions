import { useQuery } from "@tanstack/react-query";

import { whisparrSyncGetQualityProfilesOptions, type QualityProfileOffer } from "../../wire";
import { retryUnlessRefused } from "./wireErrors";

export interface QualityProfiles {
  /** In Whisparr's order, and null where they were not read. */
  readonly offered: readonly QualityProfileOffer[] | null;
  readonly reading: boolean;
  readonly readAgain: () => void;
}

/** @param wanted whether to read them. The route needs the permission to change Whisparr. */
export function useQualityProfiles(wanted: boolean): QualityProfiles {
  const query = useQuery({
    ...whisparrSyncGetQualityProfilesOptions(),
    enabled: wanted,
    retry: retryUnlessRefused,
  });
  return {
    // After a failed read the earlier profiles are dropped, because Whisparr may no longer have them.
    offered: query.isError ? null : (query.data?.qualityProfiles ?? null),
    reading: query.isFetching,
    readAgain: () => void query.refetch(),
  };
}
