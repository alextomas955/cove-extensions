import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";

import {
  whisparrSyncGetDownloadsPauseOptions,
  whisparrSyncGetDownloadsPauseQueryKey,
  whisparrSyncGetSetupCheckQueryKey,
  whisparrSyncGetWhisparrHealthQueryKey,
  whisparrSyncPauseDownloads,
  whisparrSyncResumeDownloads,
  type DownloadsPauseView,
  type SetupCheckView,
} from "../../wire";
import { OWN_FEEDBACK } from "../../common/lib/ownFeedback";
import { pressOf } from "../../common/lib/press";
import { useReconnectPoll } from "../../common/lib/useReconnectPoll";
import { useRereadSetupOnRefusal } from "../../common/lib/useSetup";
import { retryUnlessRefused } from "../../common/lib/wireErrors";
import { asyncReadOf, type AsyncRead } from "../../common/ui/asyncRead";
import type { PauseAsk, PausePress } from "./pause";

export interface UseDownloadsPause {
  readonly read: AsyncRead;
  readonly view: DownloadsPauseView | null;
  readonly press: PausePress;
  readonly act: (ask: PauseAsk) => void;
  readonly readAgain: () => void;
}

const REQUEST = { pause: whisparrSyncPauseDownloads, resume: whisparrSyncResumeDownloads };

export function useDownloadsPause(): UseDownloadsPause {
  const queryClient = useQueryClient();
  const queryKey = whisparrSyncGetDownloadsPauseQueryKey();
  const rereadSetup = useRereadSetupOnRefusal();
  const reconnectPoll = useReconnectPoll<DownloadsPauseView>(
    // Without a connection there is nothing to ask. A new one has the pause read again.
    ({ data }) => data?.state === "notRead" && data.notReadBecause !== "notConfigured",
  );
  const query = useQuery({
    ...whisparrSyncGetDownloadsPauseOptions(),
    retry: retryUnlessRefused,
    refetchInterval: reconnectPoll,
  });

  const acting = useMutation({
    mutationFn: async (ask: PauseAsk) => (await REQUEST[ask]({ throwOnError: true })).data,
    meta: OWN_FEEDBACK,
    // An answer to a read that started before the press would replace what the press answers.
    onMutate: () => queryClient.cancelQueries({ queryKey }),
    onSuccess: ({ pause }) => {
      queryClient.setQueryData(queryKey, pause);
      queryClient.setQueryData<SetupCheckView>(whisparrSyncGetSetupCheckQueryKey(), (held) =>
        held === undefined ? held : { ...held, downloadsPaused: pause.pausedAtUtc !== null },
      );
    },
    // Whisparr can take a change whose answer is lost. Awaited, so the button stays busy until the
    // page shows what holds now.
    onError: async (error) => {
      await Promise.all([rereadSetup(error), queryClient.invalidateQueries({ queryKey })]);
    },
    onSettled: () => {
      void queryClient.invalidateQueries({ queryKey: whisparrSyncGetSetupCheckQueryKey() });
      void queryClient.invalidateQueries({ queryKey: whisparrSyncGetWhisparrHealthQueryKey() });
    },
  });

  return {
    read: asyncReadOf(query),
    view: query.data ?? null,
    press: pressOf(acting),
    act: (ask) => {
      if (!acting.isPending) acting.mutate(ask);
    },
    readAgain: () => void query.refetch(),
  };
}
