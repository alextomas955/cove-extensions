/**
 * The press that started a run, kept until a page has shown how that run ended.
 *
 * Cove mounts a page anew each time the reader comes back to it, and the run goes on without the
 * page. The query cache holds the press, so it lasts until Cove itself is loaded again.
 */
import { useEffect } from "react";
import { useQueryClient, type QueryClient } from "@tanstack/react-query";

import type { Run } from "./run";

/** What the press was made on, such as a studio's id. */
type About = readonly (string | number)[];

/** @param surface the control that starts the runs. Two controls on one page have one each. */
export function keptRuns<TPress>(surface: string) {
  const surfaceKey = ["whisparrSyncKeptRun", surface] as const;
  return {
    keep(queryClient: QueryClient, about: About, press: TPress): void {
      // Without this the cache drops the press after a few minutes, and a run can take hours.
      queryClient.setQueryDefaults(surfaceKey, { gcTime: Infinity });
      queryClient.setQueryData<TPress>([...surfaceKey, ...about], press);
    },

    /** The press whose end no page has shown yet, or undefined where there is none. */
    left(queryClient: QueryClient, about: About): TPress | undefined {
      return queryClient.getQueryData<TPress>([...surfaceKey, ...about]);
    },

    /** @param run the run of the last kept press, as the page shows it */
    useForgetOnceOver(about: About, run: Run | null): void {
      const queryClient = useQueryClient();
      useEffect(() => {
        if (run === null || run.kind === "underWay") return;
        queryClient.removeQueries({ queryKey: [...surfaceKey, ...about], exact: true });
      });
    },
  };
}
