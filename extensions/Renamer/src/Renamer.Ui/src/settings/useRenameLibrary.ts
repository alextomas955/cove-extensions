/**
 * The run goes on without the page, and Cove mounts the page again each time the user returns. So
 * the query cache holds the run until a page has shown how it ended.
 */
import { useEffect, useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { errorText, isRefusal } from "@cove-extensions/ui-shared/extensionRequest";

import type { LibraryRenameEnqueued, RenamerJobStatus } from "../wire";
import {
  buildRenameLibraryError,
  buildRenameLibraryResult,
  buildRenameLibraryUnconfirmed,
  type RenameLibraryBanner,
} from "./renameLibraryBannerLogic";
import { followJobOptions } from "./followJob";
import { jobEnding } from "./jobFollowLogic";
import { renamerGetLibraryRenameResultOptions, renamerRenameLibraryMutation } from "../wire";
import { LAST_BATCH_KEY } from "./useLastBatch";

const RUN_KEY = ["renamer", "library-rename-run"] as const;

export type RenameProgress = Pick<RenamerJobStatus, "progress" | "subTask" | "etaSeconds">;

export interface UseRenameLibrary {
  renamingLibrary: boolean;
  runLibraryFeedback: RenameLibraryBanner | null;
  renameProgress: RenameProgress | null;
  renameLibrary: () => void;
}

/** @param onFinished must keep its identity between renders */
export function useRenameLibrary(onFinished: () => void): UseRenameLibrary {
  const queryClient = useQueryClient();
  const [run, setRun] = useState(
    () => queryClient.getQueryData<LibraryRenameEnqueued>(RUN_KEY) ?? null,
  );

  const start = useMutation({
    ...renamerRenameLibraryMutation(),
    // The banner reports a failure, so Cove's own message would be a second one.
    meta: { suppressGlobalError: true },
    onMutate: () => {
      setRun(null);
    },
    onSuccess: (enqueued) => {
      // Without this the cache drops the run a few minutes after the user leaves the page.
      queryClient.setQueryDefaults(RUN_KEY, { gcTime: Infinity });
      queryClient.setQueryData(RUN_KEY, enqueued);
      setRun(enqueued);
    },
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
    queryClient.removeQueries({ queryKey: RUN_KEY, exact: true });
    // Every ending may have moved files.
    void queryClient.invalidateQueries({ queryKey: LAST_BATCH_KEY });
    if (completed) onFinished();
  }, [over, completed, queryClient, onFinished]);

  function feedback(): RenameLibraryBanner | null {
    if (start.isError) {
      const text = buildRenameLibraryError(errorText(start.error), !isRefusal(start.error));
      return { kind: "error", text };
    }
    if (!over) return null;
    switch (ending.kind) {
      case "completed":
        // The rename is done, although its counts could not be read.
        return buildRenameLibraryResult(counts.data ?? null);
      case "stopped":
        return { kind: "error", text: buildRenameLibraryError(ending.detail, true) };
      case "unconfirmed":
        return { kind: "error", text: buildRenameLibraryUnconfirmed(ending.detail) };
    }
  }

  return {
    renamingLibrary: start.isPending || (run !== null && !over),
    runLibraryFeedback: feedback(),
    renameProgress: over ? null : (job.data?.job ?? null),
    renameLibrary: () => {
      start.mutate({});
    },
  };
}
