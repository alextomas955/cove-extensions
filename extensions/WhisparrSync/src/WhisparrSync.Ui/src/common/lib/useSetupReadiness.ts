import { useCallback } from "react";
import { useQuery, useQueryClient } from "@tanstack/react-query";

import {
  type SetupCheckKind,
  whisparrSyncGetSetupCheck,
  whisparrSyncGetSetupCheckOptions,
  whisparrSyncGetSetupCheckQueryKey,
  type SetupCheckView,
} from "../../wire";
import { setupBlockReason } from "./setupLogic";
import { useReconnectPoll } from "./useReconnectPoll";
import { ProblemError } from "./wireErrors";

/**
 * Why a control that changes Whisparr is unavailable, or null once every setup check passed.
 *
 * Read again while the connection check finds Whisparr unreachable or the read itself failed, so
 * the reason clears once Whisparr is back. A rejected key or a missing address changes only when
 * the reader saves the settings, so neither is read again.
 *
 * @param sentence how the failed check is named, which differs where no settings path is needed
 */
export function useSetupReadiness(
  sentence?: (kind: SetupCheckKind | undefined) => string,
): string | null {
  const reconnectPoll = useReconnectPoll<SetupCheckView>(
    (state) =>
      state.status === "error" ||
      (state.data?.items.some(
        (item) =>
          item.kind === "connection" && item.state === "failed" && item.reason === "unreachable",
      ) ??
        false),
  );
  const query = useQuery({ ...whisparrSyncGetSetupCheckOptions(), refetchInterval: reconnectPoll });
  return setupBlockReason({ view: query.data ?? null, failed: query.isError }, sentence);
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
