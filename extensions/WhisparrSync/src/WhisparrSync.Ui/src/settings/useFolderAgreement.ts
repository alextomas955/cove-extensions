/**
 * The folder agreement section's data layer: the folders whose Whisparr path Cove cannot work out,
 * the path typed under each, and the save that puts one to the instance.
 *
 * A save that settled a folder re-reads the list rather than changing it locally, because the
 * server decides which folders are listed. That folder's draft keeps the path just saved, so a field
 * still open after the save does not offer a blank, which would withdraw it. The save answer stays,
 * as the only confirmation the store worked.
 */
import { useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";

import {
  whisparrSyncGetFolderMappingsOptions,
  whisparrSyncGetFolderMappingsQueryKey,
  whisparrSyncGetSetupCheckQueryKey,
  whisparrSyncSaveFolderMappingsMutation,
  type FolderAgreementView,
} from "../wire";
import { OWN_FEEDBACK } from "../common/lib/ownFeedback";
import type { AsyncRead } from "../common/ui/asyncRegionLogic";
import { saveSettled, type FolderSaveAnswer } from "./folderAgreementLogic";

export interface UseFolderAgreement {
  readonly read: AsyncRead;
  readonly view: FolderAgreementView | null;
  /** The path typed under each folder, keyed by folder. */
  readonly drafts: Readonly<Record<string, string>>;
  /** The folder whose save is in flight, or null when none is. */
  readonly saving: string | null;
  /** What the last save under each folder came to, keyed by folder. */
  readonly answers: Readonly<Record<string, FolderSaveAnswer>>;
  readonly editPath: (root: string, next: string) => void;
  readonly save: (root: string) => void;
  /** Takes the path in force off `root`, ignoring what is typed under it. */
  readonly withdraw: (root: string) => void;
  /** Reads the folders again. */
  readonly reread: () => void;
}

export function useFolderAgreement(): UseFolderAgreement {
  const queryClient = useQueryClient();
  const query = useQuery(whisparrSyncGetFolderMappingsOptions());
  const [drafts, setDrafts] = useState<Record<string, string>>({});
  const [answers, setAnswers] = useState<Record<string, FolderSaveAnswer>>({});

  const putting = useMutation({
    ...whisparrSyncSaveFolderMappingsMutation(),
    meta: OWN_FEEDBACK,
    onSuccess: (result, { body }) => {
      const answer: FolderSaveAnswer = { kind: "answered", result };
      setAnswers((held) => ({ ...held, [body.coveRoot]: answer }));
      if (saveSettled(answer)) {
        // Not returned, so the row's save ends before the re-read does.
        void queryClient.invalidateQueries({ queryKey: whisparrSyncGetFolderMappingsQueryKey() });
      }
    },
    onError: (_err, { body }) => {
      setAnswers((held) => ({ ...held, [body.coveRoot]: { kind: "didNotReach" } }));
    },
    // The server drops its held setup reading once the save has answered, whatever it answered.
    onSettled: () => {
      void queryClient.invalidateQueries({ queryKey: whisparrSyncGetSetupCheckQueryKey() });
    },
  });

  const put = (root: string, instancePath: string) => {
    if (putting.isPending) return;
    putting.mutate({ body: { coveRoot: root, instancePath } });
  };

  return {
    // Only the first read shows as reading. A re-read keeps what is on screen until it answers.
    read: {
      reading: query.isPending,
      failed: query.isError,
      hasContent: (query.data?.roots.length ?? 0) > 0,
    },
    view: query.data ?? null,
    drafts,
    saving: putting.isPending ? putting.variables.body.coveRoot : null,
    answers,
    editPath: (root, next) => {
      setDrafts((held) => ({ ...held, [root]: next }));
    },
    save: (root) => {
      put(root, drafts[root] ?? "");
    },
    withdraw: (root) => {
      put(root, "");
    },
    reread: () => {
      void query.refetch();
    },
  };
}
