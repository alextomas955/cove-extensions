/**
 * The card for the files Whisparr imported and Cove did not, under the reason each was refused for.
 *
 * Nothing to report draws nothing, and a failed read always draws something: an absent card reads
 * as an import that went through.
 */
import { useState } from "react";
import { TriangleAlert } from "lucide-react";
import { Button, HELPER_CLASS, HueText, SectionCard } from "@cove-extensions/ui-shared";

import type { ImportBannerView, ImportRetryRequest } from "../wire";
import { DisabledControl } from "../common/ui/DisabledControl";
import { Notice, noticeTextOf } from "../common/ui/Notice";
import { NOTICE_TITLE_CLASS } from "../common/ui/NoticeBox";
import { MarkedOutcomeLine } from "../common/ui/OutcomeLine";
import { PlaceSentence } from "../common/ui/PlaceSentence";
import { PortaledConfirm } from "../common/ui/PortaledConfirm";
import type { AsyncRead } from "../common/ui/asyncRegionLogic";
import { deriveAsyncRegionState } from "../common/ui/asyncRegionLogic";
import { READ_IS_STALE, TRY_AGAIN, WAITING_FOR_WHISPARR } from "../common/ui/copy";
import {
  IMPORT_CANNOT_TRY_AGAIN,
  IMPORT_DISMISS,
  IMPORT_DISMISS_CONFIRM,
  IMPORT_FIX_THEN_TRY_AGAIN,
  IMPORT_NOT_CHECKED,
  IMPORT_NOT_FINISHED,
  IMPORT_SOME_FILES,
  IMPORT_THESE_FILES,
  IMPORT_TRIED_AGAIN_HELD,
  IMPORT_TRIED_AGAIN_REFUSED,
  IMPORT_TRYING_AGAIN,
  importedFile,
  importFilesNotListed,
  importNoLongerListed,
} from "./settingsCopy";
import { hasUnlistedFiles, importGroups, type ListedImportFile } from "./importBannerLogic";
import type { NotTakenAgain } from "./useImportBanner";

// Full width under the text on a narrow screen, and at the end of the row beside it on a wide one.
const ROW_BUTTON_CLASS = "w-full shrink-0 justify-center sm:w-auto";

export interface ImportBannerProps {
  read: AsyncRead;
  view: ImportBannerView | null;
  /** Where a browser opens Whisparr, so a Whisparr page a next step names is a link. */
  whisparrBase: string;
  onReread: () => void;
  onDismiss: () => void;
  dismissing: boolean;
  /** Whether the last dismiss did not reach Cove. */
  dismissFailed: boolean;
  onRetry: (target: ImportRetryRequest) => void;
  /** The file whose import is running again, or null. */
  retrying: ImportRetryRequest | null;
  /** The file whose last run again did not reach Cove, or null. */
  retryFailed: string | null;
  /** The file the last run did not take in, or null. */
  notTakenAgain: NotTakenAgain | null;
  /** The file the last run took in, or null. */
  takenIn: string | null;
  /** The file that was not run again because the list no longer has it, or null. */
  noLongerListed: string | null;
}

export function ImportBanner({
  read,
  view,
  whisparrBase,
  onReread,
  onDismiss,
  dismissing,
  dismissFailed,
  onRetry,
  retrying,
  retryFailed,
  notTakenAgain,
  takenIn,
  noLongerListed,
}: Readonly<ImportBannerProps>) {
  const [confirming, setConfirming] = useState(false);
  const state = deriveAsyncRegionState(read);
  const groups = importGroups(view);
  const unlisted = hasUnlistedFiles(view);
  let retried = takenIn === null ? null : importedFile(takenIn);
  if (noLongerListed !== null) retried = importNoLongerListed(noLongerListed);
  const notTried = noLongerListed !== null;

  if (groups.length === 0 && !unlisted) {
    return (
      <>
        {retried === null ? null : (
          <MarkedOutcomeLine sentence={retried} failed={notTried} coveLinks size="xs" />
        )}
        {state.status === "failed" || state.outage ? (
          <Notice
            tone="problem"
            text={{ title: IMPORT_NOT_CHECKED, body: null }}
            coveLinks
            heading="h3"
          >
            <Button variant="ghost" onClick={onReread}>
              {TRY_AGAIN}
            </Button>
          </Notice>
        ) : null}
      </>
    );
  }

  const said = dismissFailed ? IMPORT_NOT_FINISHED : retried;
  const retryable = groups.some((group) => group.files.some((file) => file.canRetry));

  function outcomeOf(path: string): string | null {
    if (retryFailed === path) return IMPORT_NOT_FINISHED;
    if (notTakenAgain?.path !== path) return null;
    return notTakenAgain.held ? IMPORT_TRIED_AGAIN_HELD : IMPORT_TRIED_AGAIN_REFUSED;
  }

  return (
    <SectionCard
      title={groups.length > 0 ? IMPORT_THESE_FILES : IMPORT_SOME_FILES}
      description={retryable ? IMPORT_FIX_THEN_TRY_AGAIN : undefined}
      badge={
        <HueText hue="amber">
          <TriangleAlert className="h-5 w-5" aria-hidden="true" />
        </HueText>
      }
    >
      {/* One block, so the empty live region adds no gap of its own. */}
      <div>
        <div className={said === null ? undefined : "pb-4"}>
          <MarkedOutcomeLine
            sentence={said}
            failed={dismissFailed || notTried}
            coveLinks
            size="xs"
          />
        </div>
        <div className="space-y-4">
          {state.outage ? (
            <Notice tone="problem" text={noticeTextOf(READ_IS_STALE)} coveLinks>
              <Button variant="ghost" onClick={onReread}>
                {TRY_AGAIN}
              </Button>
            </Notice>
          ) : null}
          {groups.map((group) => (
            <div key={group.key} className="space-y-3 border-t border-border pt-4">
              <div className="space-y-1">
                <h4 className={NOTICE_TITLE_CLASS}>{group.heading}</h4>
                <p className="text-sm text-secondary">
                  <PlaceSentence sentence={group.nextStep} whisparrBase={whisparrBase} />
                </p>
              </div>
              <ul className="list-none space-y-3">
                {group.files.map((file) => (
                  <ImportFileRow
                    key={file.path}
                    file={file}
                    // By path alone: a refusal can move the file to another reason.
                    outcome={outcomeOf(file.path)}
                    retrying={retrying}
                    onRetry={onRetry}
                  />
                ))}
              </ul>
            </div>
          ))}
          <div className="flex flex-col gap-3 border-t border-border pt-4 sm:flex-row sm:items-center sm:justify-end sm:gap-6">
            {unlisted ? (
              <p className="min-w-0 flex-1 text-sm text-secondary">
                <PlaceSentence sentence={importFilesNotListed(groups.length > 0)} />
              </p>
            ) : null}
            <DisabledControl
              name={IMPORT_DISMISS}
              variant="ghost"
              className={ROW_BUTTON_CLASS}
              reason={dismissing ? WAITING_FOR_WHISPARR : null}
              busy={dismissing}
              onClick={() => {
                setConfirming(true);
              }}
            />
          </div>
        </div>
      </div>

      {confirming ? (
        <PortaledConfirm
          label={IMPORT_DISMISS}
          message={IMPORT_DISMISS_CONFIRM}
          // No control in Cove lists the dismissed files again.
          destructive
          onConfirm={() => {
            setConfirming(false);
            onDismiss();
          }}
          onCancel={() => {
            setConfirming(false);
          }}
        />
      ) : null}
    </SectionCard>
  );
}

function ImportFileRow({
  file,
  outcome,
  retrying,
  onRetry,
}: Readonly<{
  file: ListedImportFile;
  outcome: string | null;
  retrying: ImportRetryRequest | null;
  onRetry: (target: ImportRetryRequest) => void;
}>) {
  const busy = retrying?.path === file.path;
  return (
    <li className="flex flex-col gap-2 sm:flex-row sm:items-center sm:justify-between sm:gap-4">
      <div className="min-w-0">
        <p className="break-words font-mono text-sm text-foreground">{file.path}</p>
        {file.canRetry ? (
          <div className={outcome === null ? undefined : "mt-1"}>
            <MarkedOutcomeLine sentence={outcome} failed coveLinks size="xs" />
          </div>
        ) : (
          <p className={`mt-1 ${HELPER_CLASS}`}>{IMPORT_CANNOT_TRY_AGAIN}</p>
        )}
      </div>
      {file.canRetry ? (
        <DisabledControl
          name={busy ? IMPORT_TRYING_AGAIN : TRY_AGAIN}
          nameSuffix={file.path}
          variant="ghost"
          className={ROW_BUTTON_CLASS}
          reason={retrying === null ? null : WAITING_FOR_WHISPARR}
          busy={busy}
          onClick={() => {
            onRetry({ root: file.root, path: file.path });
          }}
        />
      ) : null}
    </li>
  );
}
