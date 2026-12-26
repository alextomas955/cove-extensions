/**
 * The setup checklist's data layer: the held reading, which is asked for again while Whisparr does
 * not answer, and the press that takes a fresh one.
 *
 * A fresh reading replaces the held one in the cache, so every surface that reads the setup sees
 * it without a second request. A reading that reaches Whisparr also stores the webhook status and
 * the folders whose Whisparr path it could not work out. Both are read again, with Whisparr's
 * quality profiles, when Whisparr stops answering or answers again, and after Check again. Another
 * reading asked for in the background changes none of them.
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
import { connectionBlockReason } from "./setupStatusLogic";

export type UseSetupCheck = ReturnType<typeof useSetupCheck>;

export function useSetupCheck() {
  const queryClient = useQueryClient();
  const { state, query } = useSetup();

  const checkedAt = query.data?.checkedAtUtc;
  const answers = connectionBlockReason(state) === null;
  const dropped = state.kind === "checking";
  // A reading already held at mount was stored before the records were read.
  const seenAnswers = useRef(answers);
  const askedFor = useRef(false);
  useEffect(() => {
    if (answers === seenAnswers.current && !askedFor.current) return;
    seenAnswers.current = answers;
    askedFor.current = false;
    // A save of a new connection dropped the reading, and reads all three again itself.
    if (dropped) return;
    void queryClient.invalidateQueries({ queryKey: whisparrSyncGetCallbackStatusQueryKey() });
    void queryClient.invalidateQueries({ queryKey: whisparrSyncGetFolderMappingsQueryKey() });
    void queryClient.invalidateQueries({ queryKey: whisparrSyncGetQualityProfilesQueryKey() });
  }, [checkedAt, answers, dropped, queryClient]);

  const running = useMutation({
    ...whisparrSyncRunSetupCheckMutation(),
    meta: OWN_FEEDBACK,
    onSuccess: (view) => {
      askedFor.current = true;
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
