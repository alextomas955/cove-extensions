import { queryOptions } from "@tanstack/react-query";

import { client } from "../wire/client.gen";
import { jobEnding, nextReading, type FollowedJob, type JobReading } from "./jobReading";

const READ_INTERVAL_MS = 1000;

/** Short, so that the page soon notices when Cove is back. */
const MAX_BACKOFF_MS = 4000;

/**
 * Failed reads in a row that end the follow, about two minutes of them. Fewer would report a rename
 * as unconfirmed when Cove was only slow to answer.
 */
const FAILED_READ_ALLOWANCE = 30;

/** @param jobId null to stay idle */
export function followJobOptions(jobId: string | null) {
  return queryOptions({
    queryKey: ["renamer", "followed-job", jobId],
    enabled: jobId !== null,
    queryFn: async ({ client: queryClient, queryKey, signal }): Promise<JobReading> => {
      const { data } = await client.get({
        url: "/api/jobs/{jobId}",
        path: { jobId },
        signal,
        throwOnError: true,
      });
      return nextReading(
        queryClient.getQueryData<JobReading>(queryKey),
        data as FollowedJob,
        Date.now(),
      );
    },
    retry: FAILED_READ_ALLOWANCE - 1,
    retryDelay: (failuresBefore) =>
      Math.min(READ_INTERVAL_MS * 2 ** (failuresBefore + 1), MAX_BACKOFF_MS),
    // Cove invalidates queries each time a job finishes, and a job that has ended must not be read
    // again.
    staleTime: "static",
    refetchInterval: ({ state }) =>
      jobEnding({ data: state.data, isError: state.status === "error" }) === null
        ? READ_INTERVAL_MS
        : false,
  });
}
