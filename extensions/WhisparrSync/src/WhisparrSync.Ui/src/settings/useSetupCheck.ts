/**
 * The setup checklist's data layer: the held reading, which is asked for again while Whisparr does
 * not answer, and the press that takes a fresh one.
 *
 * A fresh reading replaces the held one in the cache, so every surface that reads the setup sees
 * it without a second request. A reading also stores the webhook status and the folders whose
 * Whisparr path it could not work out, so a new one re-reads both. It says too whether Whisparr
 * answers, so Whisparr's quality profiles are read again with them.
 */
import { useEffect, useRef } from "react";
import { useMutation, useQueryClient } from "@tanstack/react-query";

import {
  whisparrSyncGetCallbackStatusQueryKey,
  whisparrSyncGetFolderMappingsQueryKey,
  whisparrSyncGetQualityProfilesQueryKey,
  whisparrSyncGetSetupCheckQueryKey,
  whisparrSyncGetWhisparrHealthQueryKey,
  whisparrSyncRunSetupCheckMutation,
} from "../wire";
import { OWN_FEEDBACK } from "../common/lib/ownFeedback";
import { pressOf } from "../common/lib/pressLogic";
import { useSetup } from "../common/lib/useSetup";

export type UseSetupCheck = ReturnType<typeof useSetupCheck>;

export function useSetupCheck() {
  const queryClient = useQueryClient();
  const { state, query } = useSetup();
  // A failed query that holds no data goes back to pending while it is asked again. The failure
  // stands until an answer replaces it, or the card would lose its Check again at every ask.
  const failed = query.isError || (query.isPending && query.errorUpdateCount > 0);

  // A reading already held at mount was stored before the records were read.
  const checkedAt = query.data?.checkedAtUtc;
  const seenCheckedAt = useRef(checkedAt);
  useEffect(() => {
    if (checkedAt === undefined || checkedAt === seenCheckedAt.current) return;
    seenCheckedAt.current = checkedAt;
    void queryClient.invalidateQueries({ queryKey: whisparrSyncGetCallbackStatusQueryKey() });
    void queryClient.invalidateQueries({ queryKey: whisparrSyncGetFolderMappingsQueryKey() });
    void queryClient.invalidateQueries({ queryKey: whisparrSyncGetQualityProfilesQueryKey() });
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
    read: {
      reading: query.isPending && !failed,
      failed,
      hasContent: query.data !== undefined,
    },
    state,
    /** Null before any reading has answered. */
    view: query.data ?? null,
    /** The last press of Check again. */
    press: pressOf(running),
    checkAgain: () => {
      running.mutate({});
    },
  };
}
