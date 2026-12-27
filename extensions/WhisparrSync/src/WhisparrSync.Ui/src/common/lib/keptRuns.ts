/**
 * The press that started a run, kept until a page has shown how that run ended. Cove mounts a page
 * anew each time the user comes back to it, and the run goes on without the page.
 */
import { useEffect, useState } from "react";
import { useQuery, useQueryClient, type QueryClient } from "@tanstack/react-query";

import type { Press } from "./pressLogic";
import { followedRun, type Run } from "./run";
import { followRunOptions, whenFollowedRunEnds } from "./runCompletion";

/** Such as a studio's id. */
type About = readonly (string | number)[];

interface MayNameJob {
  readonly jobId?: string | null;
}

function jobOf(press: Press<unknown, MayNameJob>): string | null {
  return press.kind === "answered" ? (press.answer.jobId ?? null) : null;
}

/** @param surface the control that starts the runs. Two controls on one page have one each. */
export function keptRuns<TPress extends Press<unknown, MayNameJob>>(surface: string) {
  const surfaceKey = ["whisparrSyncKeptRun", surface] as const;

  /** The press whose end no page has shown yet. */
  function left(queryClient: QueryClient, about: About): TPress | undefined {
    return queryClient.getQueryData<TPress>([...surfaceKey, ...about]);
  }

  return {
    left,

    /** Calls `onEnd` once the run is over, also where the page is gone by then. */
    started(queryClient: QueryClient, about: About, press: TPress, onEnd: () => void): void {
      const jobId = jobOf(press);
      if (jobId === null) return;
      // Without this the cache drops the press after a few minutes, and a run can take hours.
      queryClient.setQueryDefaults(surfaceKey, { gcTime: Infinity });
      queryClient.setQueryData<TPress>([...surfaceKey, ...about], press);
      whenFollowedRunEnds(queryClient, jobId, onEnd);
    },

    /** `press`, or the press that an earlier page left while this page has made none. */
    usePress(about: About, press: TPress): TPress {
      const queryClient = useQueryClient();
      const [before] = useState(() => left(queryClient, about));
      return press.kind === "atRest" && before !== undefined ? before : press;
    },

    /**
     * Forgets the kept press once the page shows how its run ended.
     *
     * @returns the run, or null where the press started none, and when the browser learned that it
     * was over
     */
    useRun(about: About, press: TPress): { run: Run | null; endedAt: number | null } {
      const queryClient = useQueryClient();
      const jobId = jobOf(press);
      const status = useQuery(followRunOptions(jobId));
      const run = followedRun(jobId, status);
      const over = run !== null && run.kind !== "underWay";
      useEffect(() => {
        if (over) queryClient.removeQueries({ queryKey: [...surfaceKey, ...about], exact: true });
      });
      return {
        run,
        endedAt: over ? Math.max(status.dataUpdatedAt, status.errorUpdatedAt) : null,
      };
    },
  };
}
