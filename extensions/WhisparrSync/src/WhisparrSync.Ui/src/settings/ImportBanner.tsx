/**
 * The card for the files Whisparr imported and Cove did not, under the reason each was refused for.
 *
 * Nothing to report draws nothing, and a failed read always draws something: an absent card reads
 * as an import that went through.
 */
import { useState } from "react";
import { TriangleAlert } from "lucide-react";
import { Button, HELPER_CLASS, HueText, SectionCard } from "@cove-extensions/ui-shared";

import type { ImportRetryRequest } from "../wire";
import { DisabledControl } from "../common/ui/DisabledControl";
import { Notice, noticeTextOf } from "../common/ui/Notice";
import { NOTICE_TITLE_CLASS } from "../common/ui/NoticeBox";
import { MarkedOutcomeLine } from "../common/ui/OutcomeLine";
import { PlaceSentence } from "../common/ui/PlaceSentence";
import { PortaledConfirm } from "../common/ui/PortaledConfirm";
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
  IMPORT_TRYING_AGAIN,
  importFilesNotListed,
} from "./settingsCopy";
import {
  hasUnlistedFiles,
  importGroups,
  retryOutcome,
  type ListedImportFile,
} from "./importBannerLogic";
import { useImportBanner } from "./useImportBanner";

// Full width under the text on a narrow screen, and at the end of the row beside it on a wide one.
const ROW_BUTTON_CLASS = "w-full shrink-0 justify-center sm:w-auto";

export function ImportBanner({
  whisparrBase,
}: Readonly<{
  /** Where a browser opens Whisparr, so a Whisparr page a next step names is a link. */
  whisparrBase: string;
}>) {
  const { read, view, reread, dismissPress, dismiss, retryPress, retry } = useImportBanner();
  const [confirming, setConfirming] = useState(false);
  const state = deriveAsyncRegionState(read);
  const groups = importGroups(view);
  const unlisted = hasUnlistedFiles(view);
  const retried = retryOutcome(retryPress, view);
  const onCard = retried?.path === null ? retried : null;

  if (groups.length === 0 && !unlisted) {
    return (
      <>
        {onCard !== null && (
          <MarkedOutcomeLine
            sentence={onCard.sentence}
            failed={onCard.failed}
            coveLinks
            size="xs"
          />
        )}
        {(state.status === "failed" || state.outage) && (
          <Notice
            tone="problem"
            text={{ title: IMPORT_NOT_CHECKED, body: null }}
            coveLinks
            heading="h3"
          >
            <Button variant="ghost" onClick={reread}>
              {TRY_AGAIN}
            </Button>
          </Notice>
        )}
      </>
    );
  }

  const dismissing = dismissPress.kind === "inFlight";
  const said =
    dismissPress.kind === "unanswered" || dismissPress.kind === "refused"
      ? { failed: true, sentence: IMPORT_NOT_FINISHED }
      : onCard;
  const retrying = retryPress.kind === "inFlight" ? retryPress.sent.body.path : null;
  const retryable = groups.some((group) => group.files.some((file) => file.canRetry));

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
            sentence={said?.sentence ?? null}
            failed={said?.failed ?? false}
            coveLinks
            size="xs"
          />
        </div>
        <div className="space-y-4">
          {state.outage && (
            <Notice tone="problem" text={noticeTextOf(READ_IS_STALE)} coveLinks>
              <Button variant="ghost" onClick={reread}>
                {TRY_AGAIN}
              </Button>
            </Notice>
          )}
          {groups.map((group) => (
            <div key={group.key} className="space-y-3 border-t border-border pt-4">
              <div className="space-y-1">
                <h4 className={NOTICE_TITLE_CLASS}>{group.heading}</h4>
                <p className="text-sm text-secondary">
                  <PlaceSentence sentence={group.nextStep} whisparrBase={whisparrBase} coveLinks />
                </p>
              </div>
              <ul className="list-none space-y-3">
                {group.files.map((file) => (
                  <ImportFileRow
                    key={file.path}
                    file={file}
                    // By path alone: a refusal can move the file to another reason.
                    outcome={retried?.path === file.path ? retried.sentence : null}
                    retrying={retrying}
                    onRetry={retry}
                  />
                ))}
              </ul>
            </div>
          ))}
          <div className="flex flex-col gap-3 border-t border-border pt-4 sm:flex-row sm:items-center sm:justify-end sm:gap-6">
            {unlisted && (
              <p className="min-w-0 flex-1 text-sm text-secondary">
                <PlaceSentence sentence={importFilesNotListed(groups.length > 0)} coveLinks />
              </p>
            )}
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

      {confirming && (
        <PortaledConfirm
          label={IMPORT_DISMISS}
          message={IMPORT_DISMISS_CONFIRM}
          // No control in Cove lists the dismissed files again.
          destructive
          onConfirm={() => {
            setConfirming(false);
            dismiss();
          }}
          onCancel={() => {
            setConfirming(false);
          }}
        />
      )}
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
  /** The path of the file whose import is running again, or null. */
  retrying: string | null;
  onRetry: (target: ImportRetryRequest) => void;
}>) {
  const busy = retrying === file.path;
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
      {file.canRetry && (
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
      )}
    </li>
  );
}
