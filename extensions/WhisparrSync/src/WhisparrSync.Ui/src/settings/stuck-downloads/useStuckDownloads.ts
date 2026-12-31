import { useCallback, useEffect, useState } from "react";
import { useQuery, useQueryClient } from "@tanstack/react-query";

import {
  whisparrSyncCountStuckDownloadsQueryKey,
  whisparrSyncGetStuckDownloadsOptions,
  type StuckDownload,
  type StuckDownloadsView,
} from "../../wire";
import { mergeRows, type RowState } from "./stuckRows";

const LIST_INTERVAL_MS = 10_000;

/** The rows, and the last read they were made from. */
interface Shown {
  readonly read: StuckDownloadsView | undefined;
  readonly rows: readonly StuckDownload[];
}

interface StuckDownloads {
  readonly isPending: boolean;
  readonly notRead: boolean;
  /** Also the ones that left the list while the page was open. */
  readonly rows: readonly StuckDownload[];
  readonly listedIds: ReadonlySet<string>;
  /** How many wait, without the ones imported or rejected here. */
  readonly count: number;
  /** How many of those the last read listed. */
  readonly listed: number;
  readonly mayDeleteFiles: boolean;
  readonly readAgain: () => void;
  readonly onChange: (downloadId: string, state: RowState) => void;
}

/** The list, read again while it is open. It keeps the count that the other pages show up to date. */
export function useStuckDownloads(): StuckDownloads {
  const queryClient = useQueryClient();
  const query = useQuery({
    ...whisparrSyncGetStuckDownloadsOptions(),
    // A download leaves Whisparr's list some seconds after its import, and when the user decides it there.
    refetchInterval: LIST_INTERVAL_MS,
    refetchOnMount: "always",
  });
  const { refetch } = query;

  const [states, setStates] = useState<ReadonlyMap<string, RowState>>(new Map());
  const [shown, setShown] = useState<Shown>({ read: undefined, rows: [] });
  // A read that failed keeps the rows of the one before it.
  const read = query.data?.count == null ? shown.read : query.data;
  if (read !== undefined && read !== shown.read) {
    setShown({ read, rows: mergeRows(shown.rows, read.downloads) });
  }

  const readAgain = useCallback(() => void refetch(), [refetch]);
  const onChange = useCallback(
    (downloadId: string, state: RowState) => {
      setStates((before) => new Map(before).set(downloadId, state));
      if (isDone(state) || state.kind === "refused") readAgain();
    },
    [readAgain],
  );

  const listedIds = new Set(read?.downloads.map(({ downloadId }) => downloadId));
  // Whisparr goes on listing a download for some seconds after its import.
  const done = [...listedIds].filter((id) => isDone(states.get(id))).length;
  const count = (read?.count ?? 0) - done;
  // Not from a list kept from an earlier visit, which can be older than the count.
  const isRead = query.isSuccess && query.isFetchedAfterMount && query.data.count !== null;
  useEffect(() => {
    if (isRead) queryClient.setQueryData(whisparrSyncCountStuckDownloadsQueryKey(), { count });
  }, [isRead, count, queryClient]);

  return {
    isPending: query.isPending,
    notRead: query.isError || query.data?.count === null,
    rows: shown.rows,
    listedIds,
    count,
    listed: listedIds.size - done,
    mayDeleteFiles: read?.mayDeleteFiles === true,
    readAgain,
    onChange,
  };
}

const isDone = (state: RowState | undefined) =>
  state?.kind === "imported" || state?.kind === "rejected";
