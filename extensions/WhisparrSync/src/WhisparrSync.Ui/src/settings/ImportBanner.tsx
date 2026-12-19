/**
 * One block for the files Whisparr reported and Cove could not take.
 *
 * Nothing to report renders nothing. The root list and the passed-over line each appear on their
 * own.
 */
import { useState } from "react";
import { createPortal } from "react-dom";
import { ConfirmDialog } from "@cove/runtime/components";
import { Button, SectionCard, StatusText } from "@cove-extensions/ui-shared";

import type { ImportBannerView, ImportRetryRequest } from "../wire";
import { AsyncRegion } from "../common/ui/AsyncRegion";
import { StateGlyph } from "../common/ui/StateGlyph";
import type { AsyncRead } from "../common/ui/asyncRegionLogic";
import { deriveAsyncRegionState } from "../common/ui/asyncRegionLogic";
import {
  IMPORT_DISMISS,
  IMPORT_DISMISS_CONFIRM,
  IMPORT_REPORT_UNREADABLE,
  IMPORT_BLOCK_HEADING,
  IMPORT_TRIED_AGAIN_HELD,
  IMPORT_TRIED_AGAIN_REFUSED,
  IMPORT_TRY_AGAIN,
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
  onDismiss: () => void;
  dismissing: boolean;
  onRetry: (target: ImportRetryRequest) => void;
  /** The file whose import is running again, or null. */
  retrying: ImportRetryRequest | null;
  /** The file the last run did not take in, or null. */
  notTakenAgain: NotTakenAgain | null;
}

export function ImportBanner({
  read,
  view,
  now,
  onDismiss,
  dismissing,
  onRetry,
  retrying,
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
      failed={
        <SectionCard>
          <div role="alert">
            <StatusText kind="error">{IMPORT_REPORT_UNREADABLE}</StatusText>
          </div>
        </SectionCard>
      }
      content={
        <SectionCard
          title={IMPORT_BLOCK_HEADING}
          badge={
            <span className="text-red-400">
              <StateGlyph iconKey="circleAlert" className="h-5 w-5" />
            </span>
          }
          headerRight={
            <Button
              variant="ghost"
              onClick={() => {
                setConfirming(true);
              }}
              disabled={dismissing}
            >
              {IMPORT_DISMISS}
            </Button>
          }
        >
          {lines.map((line) => (
            <div key={line.root}>
              <p className="text-sm text-foreground">{headingFor(line)}</p>
              <ul className="mt-3 list-none space-y-3">
                {line.newestPaths.map((path) => (
                  <li
                    key={path.path}
                    className="flex flex-wrap items-center gap-3 border-t border-border pt-3"
                  >
                    {/* Two blocks rather than one line: a path can contain spaces, so a space
                          does not read as a boundary between it and the cause. */}
                    <div className="min-w-0 flex-1">
                      <p className="break-words font-mono text-sm text-foreground">{path.path}</p>
                      <p className="mt-1 text-sm text-secondary">{CAUSE_SENTENCES[path.cause]}</p>
                      {/* By path alone: a refusal can move the file to another line. */}
                      {notTakenAgain?.path === path.path ? (
                        <p
                          role="alert"
                          className={`mt-1 text-sm ${notTakenAgain.held ? "text-amber-400" : "text-red-400"}`}
                        >
                          {notTakenAgain.held
                            ? IMPORT_TRIED_AGAIN_HELD
                            : IMPORT_TRIED_AGAIN_REFUSED}
                        </p>
                      ) : null}
                    </div>
                    {path.canRetry ? (
                      <Button
                        variant="ghost"
                        onClick={() => {
                          onRetry({ root: line.root, path: path.path });
                        }}
                        disabled={retrying !== null}
                      >
                        {IMPORT_TRY_AGAIN}
                      </Button>
                    ) : null}
                  </li>
                ))}
              </ul>
            </div>
          ))}

          {passedOver === null ? null : <p className="text-sm text-secondary">{passedOver}</p>}

          {confirming
            ? createPortal(
                <ConfirmDialog
                  open
                  title={IMPORT_DISMISS}
                  confirmLabel={IMPORT_DISMISS}
                  message={IMPORT_DISMISS_CONFIRM}
                  onConfirm={() => {
                    setConfirming(false);
                    onDismiss();
                  }}
                  onCancel={() => {
                    setConfirming(false);
                  }}
                />,
                document.body,
              )
            : null}
        </SectionCard>
      }
    />
  );
}
