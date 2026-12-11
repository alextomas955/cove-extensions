import { useCallback } from "react";
import { useQuery, useQueryClient } from "@tanstack/react-query";

import {
  whisparrSyncGetSetupCheck,
  whisparrSyncGetSetupCheckOptions,
  whisparrSyncGetSetupCheckQueryKey,
} from "../../wire";
import { setupBlockReason } from "./setupLogic";
import { ProblemError } from "./wireErrors";

/** Why a control that changes Whisparr is unavailable, or null once every setup check passed. */
export function useSetupReadiness(): string | null {
  const query = useQuery(whisparrSyncGetSetupCheckOptions());
  return setupBlockReason({ view: query.data ?? null, failed: query.isError });
}

/** Whether the server refused a press because a setup check failed after the control last read it. */
export function isSetupRefusal(error: unknown): boolean {
  return error instanceof ProblemError && error.code === "SETUP_INCOMPLETE";
}

/**
 * A press's error handler that reads the setup again after a setup refusal, so the control then
 * states the check that failed rather than a failure to try again.
 */
export function useRereadSetupOnRefusal(): (error: unknown) => void {
  const queryClient = useQueryClient();
  return useCallback(
    (error: unknown) => {
      if (isSetupRefusal(error)) {
        void queryClient.invalidateQueries({ queryKey: whisparrSyncGetSetupCheckQueryKey() });
      }
    },
    [queryClient],
  );
}

/** The same reason for a selection handler, which owns no React tree to hold a query in. */
export async function readSetupReadiness(): Promise<string | null> {
  try {
    const { data } = await whisparrSyncGetSetupCheck({ throwOnError: true });
    return setupBlockReason({ view: data, failed: false });
  } catch {
    return setupBlockReason({ view: null, failed: true });
  }
}
