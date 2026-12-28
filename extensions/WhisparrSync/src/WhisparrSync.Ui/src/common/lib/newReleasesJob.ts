/**
 * The job of the last Monitor new releases on a performer, until another monitoring choice for that
 * performer. The menu and the Missing tab both start one, and either can overrule the other's.
 */
import { skipToken, useQuery, type QueryClient } from "@tanstack/react-query";

import type { RefusalKind, WhisparrEntityKind } from "../../wire";
import { followedRun } from "./run";
import { followRunOptions } from "./runCompletion";

const KEY = ["whisparrSyncNewReleasesJob"] as const;

/**
 * Called with the answer to every choice of what Whisparr monitors.
 *
 * @param jobId null for a choice other than new releases of a performer
 */
export function monitoringChosen(
  queryClient: QueryClient,
  [kind, coveId]: readonly [WhisparrEntityKind, number],
  refusal: RefusalKind,
  jobId: string | null,
): void {
  // Cove leaves the job alone where the choice was not carried out.
  const carriedOut = refusal === "none" || refusal === "instanceDidNotReportTheChange";
  if (kind !== "performer" || !carriedOut) return;
  // Without this the cache drops it after a few minutes, and a job can take hours.
  queryClient.setQueryDefaults(KEY, { gcTime: Infinity });
  queryClient.setQueryData<string | null>([...KEY, coveId], jobId);
}

export function useNewReleasesJob(
  kind: WhisparrEntityKind,
  coveId: number,
): { readonly jobId: string | null; readonly underWay: boolean } {
  const { data } = useQuery<string | null>({ queryKey: [...KEY, coveId], queryFn: skipToken });
  const jobId = kind === "performer" ? (data ?? null) : null;
  const run = followedRun(jobId, useQuery(followRunOptions(jobId)));
  return { jobId, underWay: run?.kind === "underWay" };
}
