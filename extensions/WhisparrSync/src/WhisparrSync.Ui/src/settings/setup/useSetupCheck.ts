/**
 * The setup checklist's data layer: the held reading, which is asked for again while Whisparr does
 * not answer, and the press that takes a fresh one.
 *
 * A fresh reading replaces the held one in the cache, so every surface that reads the setup sees
 * it without a second request. A reading that reaches Whisparr also stores the webhook status and
 * the folders whose Whisparr path it could not work out. Both are read again, with Whisparr's
 * quality profiles, when a check changes and after Check again. A background reading that finds
 * every check as it was reads none of them again.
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
} from "../../wire";
import { OWN_FEEDBACK } from "../../common/lib/ownFeedback";
import { pressOf } from "../../common/lib/pressLogic";
import { useSetup } from "../../common/lib/useSetup";

export type UseSetupCheck = ReturnType<typeof useSetupCheck>;

export function useSetupCheck() {
  const queryClient = useQueryClient();
  const { state, query } = useSetup();

  const checkedAt = query.data?.checkedAtUtc;
  // The query keeps the same array while a later reading finds every check as it was.
  const items = query.data?.items;
  // A reading already held at mount was stored before the records were read.
  const seenItems = useRef(items);
  useEffect(() => {
    // A save of a new connection drops the reading, and reads all three again itself.
    if (items === undefined || items === seenItems.current) return;
    seenItems.current = items;
    void queryClient.invalidateQueries({ queryKey: whisparrSyncGetCallbackStatusQueryKey() });
    void queryClient.invalidateQueries({ queryKey: whisparrSyncGetFolderMappingsQueryKey() });
    void queryClient.invalidateQueries({ queryKey: whisparrSyncGetQualityProfilesQueryKey() });
  }, [checkedAt, items, queryClient]);

  const running = useMutation({
    ...whisparrSyncRunSetupCheckMutation(),
    meta: OWN_FEEDBACK,
    onSuccess: (view) => {
      // Its checks count as changed, so the three are read again also where every check is as it was.
      seenItems.current = undefined;
      queryClient.setQueryData(whisparrSyncGetSetupCheckQueryKey(), view);
      // The card this reading heads also states whether Whisparr reports any issue.
      void queryClient.invalidateQueries({ queryKey: whisparrSyncGetWhisparrHealthQueryKey() });
    },
  });

  return {
    read: {
      reading: state.kind === "checking",
      failed: state.kind === "unread" || state.kind === "notPermitted",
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
