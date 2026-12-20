/**
 * One block for the files Whisparr reported and Cove could not take.
 *
 * Nothing to report renders nothing. The root list and the passed-over line each appear on their
 * own.
 */
import { useState } from "react";
import {
  Button,
  HELPER_CLASS,
  HueText,
  SectionCard,
  StatusText,
  SUBTITLE_CLASS,
} from "@cove-extensions/ui-shared";

import type { ImportBannerView, ImportRetryRequest } from "../wire";
import { AsyncRegion } from "../common/ui/AsyncRegion";
import { DisabledControl } from "../common/ui/DisabledControl";
import { OutcomeLine } from "../common/ui/OutcomeLine";
import { PlaceSentence } from "../common/ui/PlaceSentence";
import { PortaledConfirm } from "../common/ui/PortaledConfirm";
import { RefusalNotice } from "../common/ui/RefusalNotice";
import { StateGlyph } from "../common/ui/StateGlyph";
import type { AsyncRead } from "../common/ui/asyncRegionLogic";
import { deriveAsyncRegionState } from "../common/ui/asyncRegionLogic";
import {
  ACTION_DID_NOT_REACH_WHISPARR,
  READ_IS_STALE,
  TRY_AGAIN,
  WAITING_FOR_WHISPARR,
} from "../common/ui/copy";
import {
  IMPORT_DISMISS,
  IMPORT_DISMISS_CONFIRM,
  IMPORT_REPORT_UNREADABLE,
  IMPORT_BLOCK_HEADING,
  IMPORT_TRIED_AGAIN_HELD,
  IMPORT_TRIED_AGAIN_REFUSED,
  IMPORT_TRY_AGAIN,
  importRefusalsCount,
} from "./settingsCopy";
import {
  bannerLines,
  CAUSE_SENTENCES,
  hasAnythingToSay,
  headingFor,
  passedOverLine,
} from "./importBannerLogic";
import type { NotTakenAgain } from "./useImportBanner";

export interface ImportBannerProps {
  read: AsyncRead;
  view: ImportBannerView | null;
  /** The instant the recorded ages are measured against, in epoch milliseconds. */
  now: number;
  /** Where a browser opens Whisparr, so a Whisparr page a cause names is a link. */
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
}

export function ImportBanner({
  read,
  view,
  now,
  whisparrBase,
  onReread,
  onDismiss,
  dismissing,
  dismissFailed,
  onRetry,
  retrying,
  retryFailed,
  notTakenAgain,
}: Readonly<ImportBannerProps>) {
  const lines = bannerLines(view);
  const passedOver = passedOverLine(view, now);
  const [confirming, setConfirming] = useState(false);

  return (
    <AsyncRegion
      state={deriveAsyncRegionState(read)}
      // A failed read must still draw something. Drawing nothing reads as an import that went
      // through.
      available={hasAnythingToSay(view) || read.failed}
      reading={null}
      empty={null}
      outageNotice={<RefusalNotice reason={READ_IS_STALE} />}
      failed={
        <SectionCard>
          <div className="flex flex-wrap items-center gap-3">
            <p role="alert">
              <StatusText kind="error" size="sm">
                {IMPORT_REPORT_UNREADABLE}
              </StatusText>
            </p>
            <Button variant="ghost" onClick={onReread}>
              {TRY_AGAIN}
            </Button>
          </div>
        </SectionCard>
      }
      content={
        <SectionCard
          title={IMPORT_BLOCK_HEADING}
          badge={
            <HueText hue="red">
              <StateGlyph iconKey="circleAlert" className="h-5 w-5" />
            </HueText>
          }
          headerRight={
            <DisabledControl
              name={IMPORT_DISMISS}
              variant="ghost"
              reason={dismissing ? WAITING_FOR_WHISPARR : null}
              busy={dismissing}
              onClick={() => {
                setConfirming(true);
              }}
            />
          }
        >
          <OutcomeLine
            kind="error"
            sentence={dismissFailed ? ACTION_DID_NOT_REACH_WHISPARR : null}
          />
          {lines.map((line) => (
            <div key={line.root}>
              <div className="flex flex-wrap items-baseline gap-x-2">
                <h4 className={SUBTITLE_CLASS}>{headingFor(line)}</h4>
                <span className="text-xs text-muted">
                  {importRefusalsCount(line.countSinceLastSuccess)}
                </span>
              </div>
              <ul className="mt-3 list-none space-y-3">
                {line.newestPaths.map((path) => (
                  <li
                    key={path.path}
                    className="flex flex-wrap items-center gap-3 border-t border-border pt-3"
                  >
                    {/* Two blocks rather than one line: a path can contain spaces, so a space
                          does not read as a boundary between it and the cause. */}
                    <div className="min-w-0 flex-1">
                      <p className="break-words font-mono text-sm text-secondary">{path.path}</p>
                      <p className={`mt-1 ${HELPER_CLASS}`}>
                        <PlaceSentence
                          sentence={CAUSE_SENTENCES[path.cause]}
                          whisparrBase={whisparrBase}
                        />
                      </p>
                      {/* By path alone: a refusal can move the file to another line. */}
                      <RetryOutcome
                        path={path.path}
                        retryFailed={retryFailed}
                        notTakenAgain={notTakenAgain}
                      />
                    </div>
                    {path.canRetry ? (
                      <DisabledControl
                        name={IMPORT_TRY_AGAIN}
                        nameSuffix={path.path}
                        variant="ghost"
                        reason={retrying === null ? null : WAITING_FOR_WHISPARR}
                        busy={retrying?.path === path.path}
                        onClick={() => {
                          onRetry({ root: line.root, path: path.path });
                        }}
                      />
                    ) : null}
                  </li>
                ))}
              </ul>
            </div>
          ))}

          {passedOver === null ? null : <p className="text-sm text-secondary">{passedOver}</p>}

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
      }
    />
  );
}

function RetryOutcome({
  path,
  retryFailed,
  notTakenAgain,
}: Readonly<{ path: string; retryFailed: string | null; notTakenAgain: NotTakenAgain | null }>) {
  let kind: "error" | "warning" = "error";
  let sentence: string | null = null;
  if (retryFailed === path) {
    sentence = ACTION_DID_NOT_REACH_WHISPARR;
  } else if (notTakenAgain?.path === path) {
    kind = notTakenAgain.held ? "warning" : "error";
    sentence = notTakenAgain.held ? IMPORT_TRIED_AGAIN_HELD : IMPORT_TRIED_AGAIN_REFUSED;
  }
  return <OutcomeLine kind={kind} sentence={sentence} className="mt-1" />;
}
