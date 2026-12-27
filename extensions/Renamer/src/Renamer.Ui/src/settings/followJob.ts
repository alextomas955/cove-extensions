/**
 * The query that follows one job until it ends. It reads this extension's own `job-status` route: the
 * host's job route needs unrestricted read, so it refuses a scoped account even its own job.
 */
import { queryOptions } from "@tanstack/react-query";

import { renamerGetJobStatus } from "../wire";
import { jobEnding, nextReading, type JobReading } from "./jobFollowLogic";

const READ_INTERVAL_MS = 1000;

/** The longest wait after a failed read, so a host that comes back is noticed within seconds. */
const MAX_BACKOFF_MS = 4000;

/**
 * How many failed reads in a row end the follow, about two minutes of them. A shorter allowance would
 * report a rename as unconfirmed when Cove was only slow to answer.
 */
export const FAILED_READ_ALLOWANCE = 30;

/** @param jobId the job to follow, or null to stay idle. */
export function followJobOptions(jobId: string | null) {
  return queryOptions({
    queryKey: ["renamer", "followed-job", jobId],
    enabled: jobId !== null,
    queryFn: async ({ client, queryKey, signal }): Promise<JobReading> => {
      const { data } = await renamerGetJobStatus({
        path: { jobId: jobId ?? "" },
        signal,
        throwOnError: true,
      });
      return nextReading(client.getQueryData<JobReading>(queryKey), data, Date.now());
    },
    retry: FAILED_READ_ALLOWANCE - 1,
    retryDelay: (failuresBefore) =>
      Math.min(READ_INTERVAL_MS * 2 ** (failuresBefore + 1), MAX_BACKOFF_MS),
    // Only the interval reads again. An ended job is over, and Cove refreshes every query that is
    // not static each time a job finishes.
    staleTime: "static",
    refetchInterval: ({ state }) =>
      jobEnding({ data: state.data, isError: state.status === "error" }) === null
        ? READ_INTERVAL_MS
        : false,
  });
}
