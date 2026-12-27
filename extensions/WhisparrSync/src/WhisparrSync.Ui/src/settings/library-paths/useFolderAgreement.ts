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
} from "../../wire";
import { OWN_FEEDBACK } from "../../common/lib/ownFeedback";
import { pressOf } from "../../common/lib/pressLogic";
import { saveSettled, type FolderPress } from "./folderAgreementLogic";

export type UseFolderAgreement = ReturnType<typeof useFolderAgreement>;

/** What is held for some of the folders, keyed by folder. */
type ByFolder<T> = Readonly<Partial<Record<string, T>>>;

function without<T>(held: ByFolder<T>, root: string): ByFolder<T> {
  return Object.fromEntries(Object.entries(held).filter(([key]) => key !== root));
}

export function useFolderAgreement() {
  const queryClient = useQueryClient();
  const query = useQuery(whisparrSyncGetFolderMappingsOptions());
  const [drafts, setDrafts] = useState<ByFolder<string>>({});
  // One per folder, because each row keeps the answer to its own last save.
  const [answers, setAnswers] = useState<ByFolder<FolderPress>>({});
  const [opened, setOpened] = useState<ByFolder<true>>({});

  const putting = useMutation({
    ...whisparrSyncSaveFolderMappingsMutation(),
    meta: OWN_FEEDBACK,
    // A removal sends a blank path over whatever the field holds.
    onMutate: ({ body }) => drafts[body.coveRoot],
    onSuccess: (result, sent, typed) => {
      const { body } = sent;
      const answer: FolderPress = pressOf({ status: "success", variables: sent, data: result });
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
    onError: (error, sent) => {
      const answer: FolderPress = pressOf({ status: "error", variables: sent, error });
      setAnswers((held) => ({ ...held, [sent.body.coveRoot]: answer }));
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
    /** The path typed under each folder, keyed by folder. A folder nobody edited has none. */
    drafts,
    /** The last save. One runs at a time. */
    press: pressOf(putting),
    /** The last save under each folder that ended, keyed by folder. */
    answers,
    /** Whether the field under `root` is open: by a press, or because it holds an edit. */
    isOpen: (root: string) => root in opened || root in drafts,
    open: (root: string) => {
      setOpened((held) => ({ ...held, [root]: true }));
    },
    /** Closes the field, and drops what is typed in it and the answer to a save of it. */
    close: (root: string) => {
      setOpened((held) => without(held, root));
      setDrafts((held) => without(held, root));
      setAnswers((held) => without(held, root));
    },
    /** Types a path, which drops the answer to a save that settled the one before it. */
    editPath: (root: string, next: string) => {
      setDrafts((held) => ({ ...held, [root]: next }));
      setAnswers((held) => (saveSettled(held[root]) ? without(held, root) : held));
    },
    save: put,
    /** Takes the path in force off `root`, ignoring what is typed under it. */
    withdraw: (root: string) => {
      put(root, "");
    },
    readAgain: () => {
      void query.refetch();
    },
  };
}
