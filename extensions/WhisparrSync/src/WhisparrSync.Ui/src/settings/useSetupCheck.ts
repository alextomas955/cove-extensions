/**
 * The setup checklist's data layer: the held reading, and the press that takes a fresh one.
 *
 * A fresh reading replaces the held one in the cache, so every surface that reads the setup sees
 * it without a second request. A reading also stores the webhook status and the folders whose
 * Whisparr path it could not work out, so a new one re-reads both. It says too whether Whisparr
 * answers, so what an add can choose from in Whisparr is read again with them.
 */
import { useEffect, useRef } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";

import {
  whisparrSyncGetAddChoicesQueryKey,
  whisparrSyncGetCallbackStatusQueryKey,
  whisparrSyncGetFolderMappingsQueryKey,
  whisparrSyncGetSetupCheckOptions,
  whisparrSyncGetSetupCheckQueryKey,
  whisparrSyncGetWhisparrHealthQueryKey,
  whisparrSyncRunSetupCheckMutation,
  type SetupCheckView,
} from "../wire";
import { OWN_FEEDBACK } from "../common/lib/ownFeedback";
import { isPermissionRefusal, retryUnlessRefused } from "../common/lib/wireErrors";
import { asyncReadOf, type AsyncRead } from "../common/ui/asyncRegionLogic";

export interface UseSetupCheck {
  readonly read: AsyncRead;
  /** Null before any reading has answered. */
  readonly view: SetupCheckView | null;
  /** Cove refused the last read for want of a permission, which reading again needs too. */
  readonly refused: boolean;
  /** The last check again is still running. */
  readonly checking: boolean;
  /** The last check again produced no answer. */
  readonly checkFailed: boolean;
  readonly checkAgain: () => void;
}

export function useSetupCheck(): UseSetupCheck {
  const queryClient = useQueryClient();
  const query = useQuery({ ...whisparrSyncGetSetupCheckOptions(), retry: retryUnlessRefused });

  // A reading already held at mount was stored before the records were read.
  const checkedAt = query.data?.checkedAtUtc;
  const seenCheckedAt = useRef(checkedAt);
  useEffect(() => {
    if (checkedAt === undefined || checkedAt === seenCheckedAt.current) return;
    seenCheckedAt.current = checkedAt;
    void queryClient.invalidateQueries({ queryKey: whisparrSyncGetCallbackStatusQueryKey() });
    void queryClient.invalidateQueries({ queryKey: whisparrSyncGetFolderMappingsQueryKey() });
    void queryClient.invalidateQueries({ queryKey: whisparrSyncGetAddChoicesQueryKey() });
  }, [checkedAt, queryClient]);

  const running = useMutation({
    ...whisparrSyncRunSetupCheckMutation(),
    meta: OWN_FEEDBACK,
    onSuccess: (view) => {
      queryClient.setQueryData(whisparrSyncGetSetupCheckQueryKey(), view);
      // The card this reading heads also states whether Whisparr reports any issue.
      void queryClient.invalidateQueries({ queryKey: whisparrSyncGetWhisparrHealthQueryKey() });
    },
  });

  return {
    read: asyncReadOf(query),
    view: query.data ?? null,
    refused: isPermissionRefusal(query.error),
    checking: running.isPending,
    checkFailed: running.isError,
    checkAgain: () => {
      running.mutate({});
    },
  };
}
