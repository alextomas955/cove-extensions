import { useEffect, useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";

import {
  whisparrSyncCountWaitingQueryKey,
  whisparrSyncDismissImportBannerMutation,
  whisparrSyncGetImportBannerOptions,
  whisparrSyncGetImportBannerQueryKey,
  whisparrSyncRetryImportMutation,
  type ImportBannerView,
  type ImportRetryRequest,
  type WaitingCount,
} from "../../wire";
import { OWN_FEEDBACK } from "../../common/lib/ownFeedback";
import { failedPressOf, pressOf } from "../../common/lib/press";
import { requestFailure } from "../changeFailure";
import { mergeRows } from "../mergeRows";
import { listInterval } from "../waiting/listInterval";
import {
  answerOf,
  filesOf,
  listsNotAllFiles,
  rowsOf,
  type ImportFile,
  type RetryAnswer,
} from "./importCards";

/** The files, and the last read they were made from. */
interface Shown {
  readonly read: ImportBannerView | undefined;
  readonly files: readonly ImportFile[];
}

export type ImportFiles = ReturnType<typeof useImportFiles>;

/** The files that Cove did not import. It keeps the count that the other pages show up to date. */
export function useImportFiles() {
  const queryClient = useQueryClient();
  const query = useQuery({
    ...whisparrSyncGetImportBannerOptions(),
    // Cove can refuse the file of a download that the user imports on this page.
    refetchInterval: listInterval,
    refetchOnMount: "always",
  });
  const { data: read } = query;
  const [shown, setShown] = useState<Shown>({ read: undefined, files: [] });
  if (read !== undefined && read !== shown.read) {
    setShown({ read, files: mergeRows(shown.files, filesOf(read), ({ path }) => path) });
  }

  // By path alone, because a refusal can move the file to another root folder.
  const [answers, setAnswers] = useState<ReadonlyMap<string, RetryAnswer>>(new Map());
  const keepAnswer = (path: string, answer: RetryAnswer) => {
    setAnswers((before) => new Map(before).set(path, answer));
  };
  const keepList = async (answered: ImportBannerView) => {
    // A read that began before the answer can hold an older list, and would put it back.
    await queryClient.cancelQueries({ queryKey: whisparrSyncGetImportBannerQueryKey() });
    queryClient.setQueryData(whisparrSyncGetImportBannerQueryKey(), answered);
    // The user can be back on the settings page, where only the count is shown.
    void queryClient.invalidateQueries({ queryKey: whisparrSyncCountWaitingQueryKey() });
  };
  const clearing = useMutation({
    ...whisparrSyncDismissImportBannerMutation(),
    meta: OWN_FEEDBACK,
    onSuccess: keepList,
  });
  const retrying = useMutation({
    ...whisparrSyncRetryImportMutation(),
    meta: OWN_FEEDBACK,
    onMutate: ({ body }) => {
      setAnswers((before) => new Map([...before].filter(([path]) => path !== body.path)));
    },
    onSuccess: async ({ outcome, banner }, { body }) => {
      keepAnswer(body.path, answerOf(outcome));
      await keepList(banner);
    },
    onError: (error, sent) => {
      const sentence = requestFailure(failedPressOf(sent, error));
      keepAnswer(sent.body.path, { kind: "failed", sentence });
    },
  });
  const pressed = retrying.variables?.body.path ?? null;

  const listedPaths = new Set(
    read?.roots.flatMap(({ newestPaths }) => newestPaths.map(({ path }) => path)),
  );
  const listed = listedPaths.size;
  const hasUnlistedFiles = read !== undefined && listsNotAllFiles(read);
  // Not from a list kept from an earlier visit, which can be older than the count.
  const isRead = query.isSuccess && query.isFetchedAfterMount;
  useEffect(() => {
    if (!isRead) return;
    queryClient.setQueryData<WaitingCount>(
      whisparrSyncCountWaitingQueryKey(),
      (before) => before && { ...before, files: listed, hasUnlistedFiles },
    );
  }, [isRead, listed, hasUnlistedFiles, queryClient]);

  return {
    isPending: query.isPending && !query.isPaused,
    // A read that waits for the browser to be online again got no answer.
    notRead: query.isError || query.isPaused,
    read,
    /** Also the ones imported here. */
    rows: rowsOf(shown.files, listedPaths, answers),
    listed,
    hasUnlistedFiles,
    readAgain: () => {
      void query.refetch();
    },
    dismissPress: pressOf(clearing),
    /** A problem recorded after `seen` was read stays. */
    dismiss: (seen: ImportBannerView) => {
      if (!clearing.isPending) clearing.mutate({ body: seen });
    },
    /** The path that runs again now. */
    retrying: retrying.isPending ? pressed : null,
    /** The path of the last answer. */
    answered: retrying.isPending ? null : pressed,
    retry: (target: ImportRetryRequest) => {
      if (retrying.isPending) return;
      // Only the answer to the latest press is stated below the list.
      if (clearing.isError) clearing.reset();
      retrying.mutate({ body: target });
    },
  };
}
