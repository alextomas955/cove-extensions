/** The finished downloads that Whisparr does not import by itself. */
import { useAccess } from "../../common/lib/useAccess";
import { useSetup } from "../../common/lib/useSetup";
import { CHANGE_NEEDS_USE_PERMISSION } from "../../common/ui/copy";
import { PlaceSentence } from "../../common/ui/PlaceSentence";
import { RefusalNotice } from "../../common/ui/RefusalNotice";
import { WaitingList } from "../waiting/WaitingList";
import { StuckDownloadRow } from "./StuckDownloadRow";
import {
  STUCK_IMPORT,
  STUCK_IMPORT_WHEN,
  STUCK_MORE_FOLLOW,
  STUCK_NOTHING_SENT,
  STUCK_REJECT,
  STUCK_REJECT_WHEN,
  STUCK_TITLE,
  stuckWaiting,
} from "./stuckCopy";
import type { StuckDownloads } from "./useStuckDownloads";
import { WhisparrsQueueLink } from "./WhisparrsQueueLink";

export function StuckDownloadsSection({
  id,
  downloads,
  whisparrBase,
}: Readonly<{ id: string; downloads: StuckDownloads; whisparrBase: string }>) {
  const { isPending, notRead, rows, listedIds, count, listed, mayDeleteFiles, onChange } =
    downloads;
  const { canChange } = useAccess();
  const setup = useSetup().state;
  // No setup change lifts a missing permission, so it is stated first.
  const reason = canChange ? setup.sentence : CHANGE_NEEDS_USE_PERMISSION;
  const hasRows = rows.length > 0;

  return (
    <WaitingList
      id={id}
      title={STUCK_TITLE}
      count={count === 0 ? null : stuckWaiting(count, listed)}
      hint={
        <>
          {!hasRows && !isPending && !notRead && (
            <p className="mt-1 text-sm text-secondary">
              <PlaceSentence sentence={STUCK_NOTHING_SENT} whisparrBase={whisparrBase} />
            </p>
          )}
          {count > 0 && (
            <div className="mt-1 flex flex-col items-start gap-x-4 sm:flex-row sm:items-center sm:justify-between">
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
                className="min-h-11 shrink-0 items-center gap-1 text-sm text-accent hover:underline sm:min-h-0"
              />
            </div>
          )}
        </>
      }
      isPending={isPending}
      notRead={notRead}
      hasRows={hasRows}
      onReadAgain={downloads.readAgain}
    >
      {hasRows && (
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
    </WaitingList>
  );
}
