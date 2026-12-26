/**
 * The library paths' data layer: every Cove library folder, the path typed under each, and the save
 * that puts one to the instance.
 *
 * A save that settled a folder re-reads the list rather than changing it locally, because the
 * server decides what each folder's state is. The path just saved stays typed until that read
 * answers, and past one that failed, so an open field does not go back to the path before it. The
 * field then closes. The save answer stays until the next edit of that path, as the only
 * confirmation the store worked.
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
  /** The path typed under each folder, keyed by folder. A folder nobody edited has none. */
  readonly drafts: Readonly<Partial<Record<string, string>>>;
  /** The folder whose save is in flight, or null when none is. */
  readonly saving: string | null;
  /** What the last save under each folder came to, keyed by folder. */
  readonly answers: Readonly<Partial<Record<string, FolderSaveAnswer>>>;
  /** Whether the field under `root` is open: by a press, or because it holds an edit. */
  readonly isOpen: (root: string) => boolean;
  /** Opens the field under `root`. */
  readonly open: (root: string) => void;
  /** Closes it, and drops what is typed in it and the answer to a save of it. */
  readonly close: (root: string) => void;
  /** Types a path, which drops the answer to a save that settled the one before it. */
  readonly editPath: (root: string, next: string) => void;
  readonly save: (root: string, path: string) => void;
  /** Takes the path in force off `root`, ignoring what is typed under it. */
  readonly withdraw: (root: string) => void;
  /** Reads the folders again. */
  readonly reread: () => void;
}

function without<T>(held: Record<string, T>, root: string): Record<string, T> {
  return Object.fromEntries(Object.entries(held).filter(([key]) => key !== root));
}

export function useFolderAgreement(): UseFolderAgreement {
  const queryClient = useQueryClient();
  const query = useQuery(whisparrSyncGetFolderMappingsOptions());
  const [drafts, setDrafts] = useState<Record<string, string>>({});
  const [answers, setAnswers] = useState<Record<string, FolderSaveAnswer>>({});
  const [opened, setOpened] = useState<Record<string, true>>({});

  const putting = useMutation({
    ...whisparrSyncSaveFolderMappingsMutation(),
    meta: OWN_FEEDBACK,
    // A removal sends a blank path over whatever the field holds.
    onMutate: ({ body }) => drafts[body.coveRoot],
    onSuccess: (result, { body }, typed) => {
      const answer: FolderSaveAnswer = { kind: "answered", path: body.instancePath, result };
      setAnswers((held) => ({ ...held, [body.coveRoot]: answer }));
      if (saveSettled(answer)) {
        // Not returned, so the row's save ends before the re-read does.
        void queryClient
          .refetchQueries(
            { queryKey: whisparrSyncGetFolderMappingsQueryKey() },
            { throwOnError: true },
          )
          .then(
            () => {
              // An edit made while the folders were read again stays, and keeps the field open.
              setDrafts((held) =>
                held[body.coveRoot] === typed ? without(held, body.coveRoot) : held,
              );
              setOpened((held) => without(held, body.coveRoot));
            },
            // The read's own failure is on the page.
            () => undefined,
          );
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
      hasContent: query.data !== undefined,
    },
    view: query.data ?? null,
    drafts,
    saving: putting.isPending ? putting.variables.body.coveRoot : null,
    answers,
    isOpen: (root) => root in opened || root in drafts,
    open: (root) => {
      setOpened((held) => ({ ...held, [root]: true }));
    },
    close: (root) => {
      setOpened((held) => without(held, root));
      setDrafts((held) => without(held, root));
      setAnswers((held) => without(held, root));
    },
    editPath: (root, next) => {
      setDrafts((held) => ({ ...held, [root]: next }));
      setAnswers((held) => (root in held && saveSettled(held[root]) ? without(held, root) : held));
    },
    save: put,
    withdraw: (root) => {
      put(root, "");
    },
    reread: () => {
      void query.refetch();
    },
  };
}
