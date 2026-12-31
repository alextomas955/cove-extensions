import { useQuery } from "@tanstack/react-query";

import { whisparrSyncCountStuckDownloadsOptions } from "../../wire";

/**
 * How many finished downloads wait in Whisparr for the user. Null says nothing: none waits, or
 * Whisparr did not list them.
 *
 * @param enabled false while the caller has no use for it, so it sends no read
 */
export function useStuckDownloadCount(enabled = true): number | null {
  const { data } = useQuery({ ...whisparrSyncCountStuckDownloadsOptions(), enabled });
  const count = data?.count ?? 0;
  return count === 0 ? null : count;
}
