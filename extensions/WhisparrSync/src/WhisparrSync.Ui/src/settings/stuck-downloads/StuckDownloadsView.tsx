/** The finished downloads that Whisparr does not import by itself. */
import { useId, type ReactNode } from "react";
import { ArrowLeft } from "lucide-react";
import { Button, Spinner, StatusText } from "@cove-extensions/ui-shared";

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
  STUCK_IMPORT,
  STUCK_IMPORT_WHEN,
  STUCK_MORE_FOLLOW,
  STUCK_NOT_READ,
  STUCK_NOTHING_SENT,
  STUCK_REJECT,
  STUCK_REJECT_WHEN,
  STUCK_TITLE,
  stuckWaiting,
} from "./stuckCopy";
import { useStuckDownloads } from "./useStuckDownloads";
import { WhisparrsQueueLink } from "./WhisparrsQueueLink";

export function StuckDownloadsView({ whisparrBase }: Readonly<{ whisparrBase: string }>) {
  const titleId = useId();
  const {
    isPending,
    notRead,
    rows,
    listedIds,
    count,
    listed,
    mayDeleteFiles,
    readAgain,
    onChange,
  } = useStuckDownloads();
  const { canChange } = useAccess();
  const setup = useSetup().state;
  // No setup change lifts a missing permission, so it is stated first.
  const reason = canChange ? setup.sentence : CHANGE_NEEDS_USE_PERMISSION;

  if (isPending) {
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

  const hasNoRow = rows.length === 0;
  const notReadNotice = notRead && (
    <Notice tone="problem" text={{ title: STUCK_NOT_READ, body: null }} heading="h3">
      <Button variant="ghost" onClick={readAgain}>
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
              <p className="mt-1 text-sm text-secondary">
                <PlaceSentence sentence={STUCK_NOTHING_SENT} whisparrBase={whisparrBase} />
              </p>
            )}
            {count > 0 && (
              <div className="mt-1 flex flex-wrap items-baseline justify-between gap-x-4">
                {reason === null ? (
                  <p className="text-sm text-secondary">
                    <span className="font-medium text-foreground">{STUCK_IMPORT}</span>{" "}
                    {STUCK_IMPORT_WHEN}{" "}
                    <span className="font-medium text-foreground">{STUCK_REJECT}</span>{" "}
                    {STUCK_REJECT_WHEN}
                  </p>
                ) : (
                  <RefusalNotice reason={reason} />
                )}
                <WhisparrsQueueLink
                  whisparrBase={whisparrBase}
                  className="min-h-11 items-center gap-1 text-sm text-secondary hover:text-foreground sm:min-h-0"
                />
              </div>
            )}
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
                  mayDeleteFiles={mayDeleteFiles}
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
        className="inline-flex min-h-11 items-center gap-1 rounded-md pr-2 text-sm text-secondary transition hover:text-foreground sm:min-h-0 sm:rounded-none sm:pr-0"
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
