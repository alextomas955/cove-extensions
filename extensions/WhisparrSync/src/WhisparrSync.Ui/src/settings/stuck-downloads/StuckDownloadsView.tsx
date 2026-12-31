/** The finished downloads that Whisparr does not import by itself. */
import { useCallback, useEffect, useId, useState, type ReactNode } from "react";
import { ArrowLeft } from "lucide-react";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { Button, Spinner, StatusText } from "@cove-extensions/ui-shared";

import {
  whisparrSyncCountStuckDownloadsQueryKey,
  whisparrSyncGetStuckDownloadsOptions,
  type StuckDownload,
  type StuckDownloadsView as View,
} from "../../wire";
import { useAccess } from "../../common/lib/useAccess";
import { useSetup } from "../../common/lib/useSetup";
import { CHANGE_NEEDS_USE_PERMISSION, TRY_AGAIN } from "../../common/ui/copy";
import { Notice } from "../../common/ui/Notice";
import { PlaceSentence } from "../../common/ui/PlaceSentence";
import { RefusalNotice } from "../../common/ui/RefusalNotice";
import { BACK_TO_SETTINGS, SETTINGS_ARE_BEING_READ } from "../settingsCopy";
import { closeSettingsView } from "./settingsView";
import { StuckDownloadRow } from "./StuckDownloadRow";
import {
  STUCK_COMPARE,
  STUCK_IMPORT,
  STUCK_MORE_FOLLOW,
  STUCK_NOT_READ,
  STUCK_NOTHING_SENT,
  STUCK_TITLE,
  stuckWaiting,
} from "./stuckCopy";
import { mergeRows, type RowState } from "./stuckRows";

const LIST_INTERVAL_MS = 10_000;

/** The rows, and the last read they were made from. */
interface Shown {
  readonly read: View | undefined;
  readonly rows: readonly StuckDownload[];
}

const TEXT_CLASS = "mt-1 text-sm text-secondary";

export function StuckDownloadsView({ whisparrBase }: Readonly<{ whisparrBase: string }>) {
  const titleId = useId();
  const queryClient = useQueryClient();
  const query = useQuery({
    ...whisparrSyncGetStuckDownloadsOptions(),
    // A download leaves Whisparr's list some seconds after its import, and when the user decides it there.
    refetchInterval: LIST_INTERVAL_MS,
    refetchOnMount: "always",
  });
  const { refetch } = query;
  const { canChange } = useAccess();
  const setup = useSetup().state;
  // No setup change lifts a missing permission, so it is stated first.
  const reason = canChange ? setup.sentence : CHANGE_NEEDS_USE_PERMISSION;

  const [states, setStates] = useState<ReadonlyMap<string, RowState>>(new Map());
  const [shown, setShown] = useState<Shown>({ read: undefined, rows: [] });
  // A read that failed keeps the rows of the one before it.
  const read = query.data?.count == null ? shown.read : query.data;
  if (read !== undefined && read !== shown.read) {
    setShown({ read, rows: mergeRows(shown.rows, read.downloads) });
  }

  const onChange = useCallback(
    (downloadId: string, state: RowState) => {
      setStates((before) => new Map(before).set(downloadId, state));
      if (state.kind === "imported" || state.kind === "refused") void refetch();
    },
    [refetch],
  );

  // Whisparr goes on listing a download for some seconds after its import.
  const imported = (read?.downloads ?? []).filter(
    ({ downloadId }) => states.get(downloadId)?.kind === "imported",
  ).length;
  const count = (read?.count ?? 0) - imported;
  // Not from a list kept from an earlier visit, which can be older than the count.
  const isRead = query.isSuccess && query.isFetchedAfterMount && query.data.count !== null;
  useEffect(() => {
    if (isRead) queryClient.setQueryData(whisparrSyncCountStuckDownloadsQueryKey(), { count });
  }, [isRead, count, queryClient]);

  if (query.isPending) {
    return (
      <>
        <BackLink />
        <div className="flex items-center gap-3">
          <Spinner />
          <StatusText kind="muted">{SETTINGS_ARE_BEING_READ}</StatusText>
        </div>
      </>
    );
  }

  const notRead = query.isError || query.data.count === null;
  const listed = (read?.downloads.length ?? 0) - imported;
  const listedIds = new Set(read?.downloads.map(({ downloadId }) => downloadId));
  const { rows } = shown;
  const hasNoRow = rows.length === 0;
  const notReadNotice = notRead && (
    <Notice tone="problem" text={{ title: STUCK_NOT_READ, body: null }} heading="h3">
      <Button
        variant="ghost"
        onClick={() => {
          void refetch();
        }}
      >
        {TRY_AGAIN}
      </Button>
    </Notice>
  );
  return (
    <>
      <BackLink />
      {hasNoRow && notReadNotice}
      {!(notRead && hasNoRow) && (
        <section aria-labelledby={titleId} className="space-y-4">
          <ViewHeader
            titleId={titleId}
            title={STUCK_TITLE}
            count={count === 0 ? null : stuckWaiting(count, listed)}
          >
            {hasNoRow && (
              <p className={TEXT_CLASS}>
                <PlaceSentence sentence={STUCK_NOTHING_SENT} whisparrBase={whisparrBase} />
              </p>
            )}
            {count > 0 &&
              (reason === null ? (
                <p className={TEXT_CLASS}>
                  <span className="font-medium text-foreground">{STUCK_IMPORT}</span>{" "}
                  {STUCK_COMPARE}
                </p>
              ) : (
                <div className="mt-1">
                  <RefusalNotice reason={reason} />
                </div>
              ))}
          </ViewHeader>
          {!hasNoRow && (
            <ul className="list-none space-y-4">
              {rows.map((download) => (
                <StuckDownloadRow
                  key={download.downloadId}
                  download={download}
                  isListed={listedIds.has(download.downloadId)}
                  whisparrBase={whisparrBase}
                  reason={reason}
                  onChange={onChange}
                />
              ))}
            </ul>
          )}
          {count > listed && (
            <p className="text-sm text-secondary">
              <PlaceSentence sentence={STUCK_MORE_FOLLOW} whisparrBase={whisparrBase} />
            </p>
          )}
          {count === 0 && !hasNoRow && (
            <div className="flex justify-end">
              <Button variant="ghost" onClick={closeSettingsView}>
                {BACK_TO_SETTINGS}
              </Button>
            </div>
          )}
        </section>
      )}
      {/* Below the rows, so it does not move them. */}
      {!hasNoRow && notReadNotice}
    </>
  );
}

function BackLink() {
  return (
    <div>
      <button
        type="button"
        className="inline-flex min-h-9 items-center gap-1 rounded-md pr-2 text-sm text-secondary transition hover:text-foreground sm:min-h-0 sm:rounded-none sm:pr-0"
        onClick={closeSettingsView}
      >
        <ArrowLeft className="h-4 w-4" aria-hidden="true" /> {BACK_TO_SETTINGS}
      </button>
    </div>
  );
}

function ViewHeader({
  titleId,
  title,
  count,
  children,
}: Readonly<{
  titleId: string;
  title: string;
  /** Null draws no count. */
  count: string | null;
  children?: ReactNode;
}>) {
  return (
    <header>
      <div className="flex flex-wrap items-baseline gap-x-3">
        <h3 id={titleId} className="text-base font-semibold text-foreground">
          {title}
        </h3>
        {count !== null && (
          <span className="shrink-0 text-sm text-secondary tabular-nums">{count}</span>
        )}
      </div>
      {children}
    </header>
  );
}
