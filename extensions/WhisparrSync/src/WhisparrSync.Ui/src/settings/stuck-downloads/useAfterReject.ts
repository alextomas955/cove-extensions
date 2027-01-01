import { useQuery } from "@tanstack/react-query";

import { whisparrSyncGetStuckAfterRejectOptions, type StuckAfterReject } from "../../wire";

/** What Whisparr does next where the user rejects the download. Null while it is not known yet. */
export function useAfterReject(downloadId: string): StuckAfterReject | null {
  const { data, isError } = useQuery({
    ...whisparrSyncGetStuckAfterRejectOptions({ query: { downloadId } }),
    // The user can change Whisparr between two questions, so no answer is kept for the next one.
    gcTime: 0,
  });
  return isError ? { search: "unknown", title: "" } : (data ?? null);
}
