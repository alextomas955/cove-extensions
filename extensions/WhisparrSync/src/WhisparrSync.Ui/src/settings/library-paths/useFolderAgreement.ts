/**
 * A save that settled a folder reads the list again, because the server decides each folder's
 * state. The path just saved stays typed until that read answers, so an open field does not go back
 * to the path before it.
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

type ByFolder<T> = Readonly<Partial<Record<string, T>>>;

function without<T>(held: ByFolder<T>, root: string): ByFolder<T> {
  return Object.fromEntries(Object.entries(held).filter(([key]) => key !== root));
}

export function useFolderAgreement() {
  const queryClient = useQueryClient();
  const query = useQuery(whisparrSyncGetFolderMappingsOptions());
  const [drafts, setDrafts] = useState<ByFolder<string>>({});
  const [answers, setAnswers] = useState<ByFolder<FolderPress>>({});
  const [opened, setOpened] = useState<ByFolder<true>>({});

  const putting = useMutation({
    ...whisparrSyncSaveFolderMappingsMutation(),
    meta: OWN_FEEDBACK,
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
            // The page shows the read's own failure.
            () => undefined,
          );
      }
    },
    onError: (error, sent) => {
      const answer: FolderPress = pressOf({ status: "error", variables: sent, error });
      setAnswers((held) => ({ ...held, [sent.body.coveRoot]: answer }));
    },
    // The server drops its held setup reading once a save has answered, whatever it answered.
    onSettled: () => {
      void queryClient.invalidateQueries({ queryKey: whisparrSyncGetSetupCheckQueryKey() });
    },
  });

  const put = (root: string, instancePath: string) => {
    if (putting.isPending) return;
    putting.mutate({ body: { coveRoot: root, instancePath } });
  };

  return {
    read: {
      reading: query.isPending,
      failed: query.isError,
      hasContent: query.data !== undefined,
    },
    view: query.data ?? null,
    drafts,
    /** One save runs at a time. */
    press: pressOf(putting),
    answers,
    /** Open by a press, or because it holds an edit. */
    isOpen: (root: string) => root in opened || root in drafts,
    open: (root: string) => {
      setOpened((held) => ({ ...held, [root]: true }));
    },
    close: (root: string) => {
      setOpened((held) => without(held, root));
      setDrafts((held) => without(held, root));
      setAnswers((held) => without(held, root));
    },
    editPath: (root: string, next: string) => {
      setDrafts((held) => ({ ...held, [root]: next }));
      setAnswers((held) => (saveSettled(held[root]) ? without(held, root) : held));
    },
    save: put,
    withdraw: (root: string) => {
      put(root, "");
    },
    readAgain: () => {
      void query.refetch();
    },
  };
}
