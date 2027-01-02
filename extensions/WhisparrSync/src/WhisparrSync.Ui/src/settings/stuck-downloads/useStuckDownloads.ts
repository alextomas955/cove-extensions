import { useCallback, useEffect, useState } from "react";
import { useQuery, useQueryClient } from "@tanstack/react-query";

import {
  whisparrSyncCountWaitingQueryKey,
  whisparrSyncGetStuckDownloadsOptions,
  type StuckDownload,
  type StuckDownloadsView,
  type WaitingCount,
} from "../../wire";
import { mergeRows } from "../mergeRows";
import { listInterval } from "../waiting/listInterval";
import type { RowState } from "./stuckRows";

/** The rows, and the last read they were made from. */
interface Shown {
  readonly read: StuckDownloadsView | undefined;
  readonly rows: readonly StuckDownload[];
}

export interface StuckDownloads {
  readonly isPending: boolean;
  readonly notRead: boolean;
  /** Also the ones that left the list while the page was open. */
  readonly rows: readonly StuckDownload[];
  readonly listedIds: ReadonlySet<string>;
  /** How many wait, without the ones imported or rejected here. */
  readonly count: number;
  /** How many of those the last read listed. */
  readonly listed: number;
  /** Whether Whisparr has still to answer for a press. */
  readonly isDeciding: boolean;
  readonly mayDeleteFiles: boolean;
  readonly readAgain: () => void;
  readonly onChange: (downloadId: string, state: RowState) => void;
}

/**
 * The list, read again while it is open. It keeps the count that the other pages show up to date.
 *
 * @param isConnected false where no Whisparr is connected, so none is asked and the list is empty
 */
export function useStuckDownloads(isConnected: boolean): StuckDownloads {
  const queryClient = useQueryClient();
  const query = useQuery({
    ...whisparrSyncGetStuckDownloadsOptions(),
    enabled: isConnected,
    // A download leaves Whisparr's list some seconds after its import, and when the user decides it there.
    refetchInterval: listInterval,
    refetchOnMount: "always",
  });
  const { refetch } = query;
  // The list of a Whisparr that was connected before can still be kept.
  const data = isConnected ? query.data : undefined;

  const [states, setStates] = useState<ReadonlyMap<string, RowState>>(new Map());
  const [shown, setShown] = useState<Shown>({ read: undefined, rows: [] });
  // A read that failed keeps the rows of the one before it.
  const read = data?.count == null ? shown.read : data;
  if (read !== undefined && read !== shown.read) {
    setShown({ read, rows: mergeRows(shown.rows, read.downloads, ({ downloadId }) => downloadId) });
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
    if (!isRead) return;
    queryClient.setQueryData<WaitingCount>(
      whisparrSyncCountWaitingQueryKey(),
      (before) => before && { ...before, downloads: count },
    );
  }, [isRead, count, queryClient]);

  return {
    isPending: isConnected && query.isPending,
    notRead: isConnected && (query.isError || data?.count === null),
    rows: shown.rows,
    listedIds,
    count,
    listed: listedIds.size - done,
    isDeciding: [...states.values()].some(
      ({ kind }) => kind === "importing" || kind === "rejecting",
    ),
    mayDeleteFiles: read?.mayDeleteFiles === true,
    readAgain,
    onChange,
  };
}

const isDone = (state: RowState | undefined) =>
  state?.kind === "imported" || state?.kind === "rejected";
