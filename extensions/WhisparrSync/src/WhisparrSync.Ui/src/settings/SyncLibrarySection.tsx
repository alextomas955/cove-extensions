/**
 * Adds the library to Whisparr. A count comes first and says what a sync would do, so the sync is
 * offered only beside one.
 *
 * No progress readout here. Cove's job list is the progress surface. Of a job-status read, only how
 * the run ended reaches this component.
 */
import { useState, type ReactNode } from "react";
import { HELPER_CLASS, SectionCard, Spinner, StatusText, Toggle } from "@cove-extensions/ui-shared";

import type { SyncPreviewView } from "../wire";
import { problemIn, startFailure } from "../common/lib/run";
import { AsyncRegion } from "../common/ui/AsyncRegion";
import { DisabledControl } from "../common/ui/DisabledControl";
import { OutcomeLine, type StatusOutcome } from "../common/ui/OutcomeLine";
import { InAppLink, PlaceSentence } from "../common/ui/PlaceSentence";
import { PortaledConfirm } from "../common/ui/PortaledConfirm";
import { RUN_WAS_NOT_STARTED, groupThousands } from "../common/ui/copy";
import {
  SYNC_ALREADY_IN_WHISPARR,
  SYNC_ALREADY_RUNNING,
  SYNC_ALSO_MONITOR,
  SYNC_COUNT,
  SYNC_COUNT_AGAIN,
  SYNC_COUNT_DID_NOT_FINISH,
  SYNC_COUNTED_BEFORE_LAST_SYNC,
  SYNC_IS_COUNTING,
  SYNC_IS_STARTING,
  SYNC_LIBRARY,
  SYNC_MONITORED_MAY_UPGRADE,
  SYNC_NOT_YET_IN_WHISPARR,
  SYNC_RECOUNT_DID_NOT_FINISH,
  SYNC_REGISTERS_THE_SCENES_YOU_OWN,
  SYNC_SHOW_SKIPPED_VIDEOS,
  SYNC_TITLE,
  syncCountedSentence,
  syncCountFinishedSentence,
  syncLastSyncedSentence,
  syncNoFileRecordedSentence,
  syncResultSentence,
  syncSkippedLabel,
  syncSkippedReason,
} from "./settingsCopy";
import { hasFailed } from "./changeFailureLogic";
import { describeInstant } from "./relativeTimeLogic";
import { skippedVideosHref, syncConfirmation, syncDisabledReason } from "./syncLibraryLogic";
import { useKeptFocus } from "./useKeptFocus";
import type { UseSyncLibrary } from "./useSyncLibrary";

export function SyncLibrarySection({
  sync,
  now,
  setupReason,
  connectionReason,
}: Readonly<{
  sync: UseSyncLibrary;
  /** The instant the counts' age is measured against. */
  now: number;
  /** Why nothing can be sent while a setup check fails, or null once every check passed. */
  setupReason: string | null;
  /** Why Whisparr cannot be reached for a count, or null once the connection check passed. */
  connectionReason: string | null;
}>) {
  const { counts, preview, counting, recountFailed, syncRunning, monitorAlso, lastSyncedAt } = sync;
  const starting = sync.press.kind === "inFlight";
  const [confirming, setConfirming] = useState(false);
  // A run started elsewhere answers the question this dialog asks.
  if (confirming && syncRunning) setConfirming(false);
  // The line under the controls answers the last press, so a count after a run replaces the run's
  // result and a run replaces the count's.
  const [lastPress, setLastPress] = useState<"count" | "sync" | null>(null);
  // A run found by a read replaced no button that was pressed here, so it takes no focus.
  const pressed = syncRunning && lastPress === "sync";
  const running = useKeptFocus(pressed, pressed);

  const failure = recountFailed ? SYNC_RECOUNT_DID_NOT_FINISH : SYNC_COUNT_DID_NOT_FINISH;
  const identified = counts !== null && counts.notYetThere + counts.alreadyThere > 0;
  const syncReason =
    counts === null
      ? null
      : syncDisabledReason({ setupReason, starting, counting, counts, monitorAlso });
  const countFinished =
    lastPress === "count" &&
    !counting &&
    counts !== null &&
    preview.status === "content" &&
    !preview.outage;

  const outcome = syncRunning || lastPress === "count" ? null : syncOutcome(sync);

  return (
    <SectionCard title={SYNC_TITLE} description={SYNC_REGISTERS_THE_SCENES_YOU_OWN}>
      {!syncRunning && (
        <>
          <AsyncRegion
            state={preview}
            // The line beside the controls says that a count runs.
            reading={null}
            content={counts === null ? null : <Figures counts={counts} />}
            empty={null}
            outageNotice={<StatusText kind="error">{failure}</StatusText>}
            failed={<StatusText kind="error">{failure}</StatusText>}
          />

          {setupReason === null && identified && (
            <AlsoMonitor
              checked={monitorAlso}
              onChange={sync.chooseMonitorAlso}
              starting={starting}
            />
          )}

          <div
            className="flex flex-wrap items-center gap-3"
            aria-busy={counting || starting ? true : undefined}
          >
            {counts !== null && (
              <DisabledControl
                name={SYNC_LIBRARY}
                variant="primary"
                reason={syncReason}
                busy={starting}
                // A count in flight is already stated in the card, once.
                showReason={syncReason !== SYNC_IS_COUNTING}
                onClick={() => {
                  setConfirming(true);
                }}
              />
            )}
            <DisabledControl
              name={counts === null && !recountFailed ? SYNC_COUNT : SYNC_COUNT_AGAIN}
              variant={counts === null && lastSyncedAt === null ? "primary" : "ghost"}
              reason={counting ? SYNC_IS_COUNTING : connectionReason}
              showReason={!counting && counts === null}
              onClick={() => {
                setLastPress("count");
                sync.count();
              }}
            />
            <p role="status" aria-live="polite">
              {counting && (
                <span className="flex items-center gap-2 text-secondary">
                  <Spinner className="h-4 w-4 shrink-0" />
                  <StatusText kind="muted">{SYNC_IS_COUNTING}</StatusText>
                </span>
              )}
              {countFinished && (
                <span className="sr-only">{syncCountFinishedSentence(counts)}</span>
              )}
            </p>
            {!counting && (
              <Age
                sentence={ageSentence({
                  counts,
                  recountFailed,
                  lastSyncedAt: lastSyncedAt ?? null,
                  now,
                })}
              />
            )}
          </div>
        </>
      )}

      <div>
        <div ref={running} tabIndex={-1} role="status" aria-live="polite" className="outline-none">
          {syncRunning && (
            <span className="flex items-center gap-2 text-sm text-secondary">
              <Spinner className="h-4 w-4 shrink-0" />
              <span className="min-w-0">
                <PlaceSentence sentence={SYNC_ALREADY_RUNNING} coveLinks />
              </span>
            </span>
          )}
        </div>
        <OutcomeLine
          kind={outcome?.kind ?? "muted"}
          sentence={outcome?.sentence ?? null}
          coveLinks
        />
      </div>

      {confirming && counts !== null && (
        <PortaledConfirm
          label={SYNC_LIBRARY}
          message={syncConfirmation(counts, monitorAlso)}
          destructive={false}
          onConfirm={() => {
            setConfirming(false);
            setLastPress("sync");
            sync.sync();
          }}
          onCancel={() => {
            setConfirming(false);
          }}
        />
      )}
    </SectionCard>
  );
}

/** How the last sync this page started came out, or null where it has nothing to say yet. */
function syncOutcome({ press, run }: UseSyncLibrary): StatusOutcome | null {
  if (hasFailed(press)) return startFailure(press);
  if (press.kind === "answered" && press.answer.jobId === null) {
    return { kind: "error", sentence: RUN_WAS_NOT_STARTED };
  }
  return run === null || run.kind === "underWay"
    ? null
    : { kind: problemIn(run) ?? "success", sentence: syncResultSentence(run.line) };
}

function AlsoMonitor({
  checked,
  onChange,
  starting,
}: Readonly<{ checked: boolean; onChange: (checked: boolean) => void; starting: boolean }>) {
  return (
    <div title={starting ? SYNC_IS_STARTING : undefined}>
      <Toggle
        label={
          <span className="text-foreground">
            {SYNC_ALSO_MONITOR}
            {/* A title reaches a pointer alone, so the name carries the reason too. */}
            {starting && <span className="sr-only">{SYNC_IS_STARTING}</span>}
          </span>
        }
        helper={SYNC_MONITORED_MAY_UPGRADE}
        checked={checked}
        onChange={onChange}
        disabled={starting}
      />
    </div>
  );
}

/** When the figures were taken, or before any figures, when the last sync finished. */
function ageSentence({
  counts,
  recountFailed,
  lastSyncedAt,
  now,
}: {
  counts: SyncPreviewView | null;
  recountFailed: boolean;
  lastSyncedAt: string | null;
  now: number;
}): string | null {
  if (counts !== null) {
    return recountFailed
      ? SYNC_COUNTED_BEFORE_LAST_SYNC
      : syncCountedSentence(describeInstant(counts.countedAt, now));
  }
  return lastSyncedAt === null ? null : syncLastSyncedSentence(describeInstant(lastSyncedAt, now));
}

function Age({ sentence }: Readonly<{ sentence: string | null }>) {
  return sentence === null ? null : (
    <p>
      <StatusText kind="muted">{sentence}</StatusText>
    </p>
  );
}

function Figures({ counts }: Readonly<{ counts: SyncPreviewView }>) {
  return (
    // One row per figure on a narrow page, where three columns leave each label a word wide.
    <div className="grid grid-cols-1 gap-4 sm:grid-cols-3">
      <Figure label={SYNC_NOT_YET_IN_WHISPARR} value={counts.notYetThere} />
      <Figure label={SYNC_ALREADY_IN_WHISPARR} value={counts.alreadyThere}>
        {counts.withNoFileRecorded === 0
          ? null
          : syncNoFileRecordedSentence(counts.withNoFileRecorded)}
      </Figure>
      <Figure label={syncSkippedLabel(counts.source)} value={counts.skipped}>
        {counts.skipped === 0 ? null : (
          <>
            <InAppLink href={skippedVideosHref(counts.endpoint)}>
              {SYNC_SHOW_SKIPPED_VIDEOS}
            </InAppLink>
            <span className="mt-1 block">{syncSkippedReason(counts.source)}</span>
          </>
        )}
      </Figure>
    </div>
  );
}

function Figure({
  label,
  value,
  children,
}: Readonly<{ label: string; value: number; children?: ReactNode }>) {
  return (
    <div className="min-w-0 space-y-0.5">
      <p className="text-xl font-semibold text-foreground">{groupThousands(value)}</p>
      <p className="text-sm text-secondary">{label}</p>
      {children !== null && children !== undefined && <p className={HELPER_CLASS}>{children}</p>}
    </div>
  );
}
