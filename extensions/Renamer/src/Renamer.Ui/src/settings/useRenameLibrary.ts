/**
 * The run goes on without the page, and Cove mounts the page again each time the user returns. So
 * the query cache holds the run until the page that showed how it ended is left.
 */
import { useEffect } from "react";
import {
  skipToken,
  useIsMutating,
  useMutation,
  useQuery,
  useQueryClient,
} from "@tanstack/react-query";
import { errorText, isRefusal } from "@cove-extensions/ui-shared/extensionRequest";

import type { LibraryRenameEnqueued } from "../wire";
import {
  buildRenameLibraryRefused,
  buildRenameLibraryResult,
  buildRenameLibraryStopped,
  buildRenameLibraryUnconfirmed,
  type RenameLibraryBanner,
} from "./renameLibraryBanner";
import { followJobOptions } from "./followJob";
import { jobEnding, type FollowedJob } from "./jobReading";
import { renamerGetLibraryRenameResultOptions, renamerRenameLibraryMutation } from "../wire";
import { LAST_BATCH_KEY } from "./useLastBatch";

const RUN_KEY = ["renamer", "library-rename-run"] as const;

export type RenameProgress = Pick<FollowedJob, "progress" | "subTask" | "etaSeconds">;

export interface UseRenameLibrary {
  renamingLibrary: boolean;
  runLibraryFeedback: RenameLibraryBanner | null;
  renameProgress: RenameProgress | null;
  renameLibrary: () => void;
  /** Zero until this page starts a run. */
  runStartedAt: number;
}

/** @param onFinished must keep its identity between renders */
export function useRenameLibrary(onFinished: () => void): UseRenameLibrary {
  const queryClient = useQueryClient();
  const { data: run = null } = useQuery<LibraryRenameEnqueued | null>({
    queryKey: RUN_KEY,
    queryFn: skipToken,
    // The cache would drop the run a few minutes after the user leaves the page.
    gcTime: Infinity,
  });
  // Also true for a request that an earlier mount of the page sent.
  const starting = useIsMutating({ mutationKey: RUN_KEY }) > 0;

  const start = useMutation({
    ...renamerRenameLibraryMutation(),
    mutationKey: RUN_KEY,
    // The banner reports a failure, so Cove's own message would be a second one.
    meta: { suppressGlobalError: true },
    onMutate: () => queryClient.setQueryData(RUN_KEY, null),
    onSuccess: (enqueued) => queryClient.setQueryData(RUN_KEY, enqueued),
    onError: (err) => {
      // The route authorizes before it enqueues, so only a refusal says that no rename began.
      if (!isRefusal(err)) void queryClient.invalidateQueries({ queryKey: LAST_BATCH_KEY });
    },
  });

  const job = useQuery(followJobOptions(run?.jobId ?? null));
  const ending = jobEnding(job);
  const completed = ending?.kind === "completed";
  // By the run's own id, so that a later run is not reported as this one.
  const counts = useQuery({
    ...renamerGetLibraryRenameResultOptions({ path: { runId: run?.runId ?? "" } }),
    enabled: completed,
    retry: false,
    staleTime: "static",
  });
  const over = ending !== null && !(completed && counts.isPending);

  useEffect(() => {
    if (!over) return;
    // Every ending may have moved files.
    void queryClient.invalidateQueries({ queryKey: LAST_BATCH_KEY });
    if (completed) onFinished();
  }, [over, completed, queryClient, onFinished]);

  useEffect(() => {
    if (!over) return;
    // The next rename may have replaced it already.
    return () => {
      queryClient.setQueryData<LibraryRenameEnqueued | null>(RUN_KEY, (kept) =>
        kept === run ? null : kept,
      );
    };
  }, [over, run, queryClient]);

  function feedback(): RenameLibraryBanner | null {
    if (start.isError) {
      const detail = errorText(start.error);
      return {
        kind: "error",
        text: isRefusal(start.error)
          ? buildRenameLibraryRefused(detail)
          : buildRenameLibraryUnconfirmed(detail),
      };
    }
    if (!over) return null;
    switch (ending.kind) {
      case "completed":
        // The rename is done, although its counts could not be read.
        return buildRenameLibraryResult(counts.data ?? null);
      case "stopped":
        return { kind: "error", text: buildRenameLibraryStopped(ending.detail) };
      case "unconfirmed":
        return {
          kind: "error",
          // The next sentence starts with "It may still be running", which must mean the job and not
          // Cove.
          text: buildRenameLibraryUnconfirmed(
            job.isError ? `${ending.detail} when asked about this job` : ending.detail,
          ),
        };
    }
  }

  return {
    renamingLibrary: starting || (run !== null && !over),
    runLibraryFeedback: feedback(),
    renameProgress: over ? null : (job.data?.job ?? null),
    renameLibrary: () => start.mutate({}),
    runStartedAt: start.submittedAt,
  };
}
