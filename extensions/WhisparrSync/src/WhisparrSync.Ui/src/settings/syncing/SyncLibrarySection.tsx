/** A count comes first and says what a sync would do. Both show how far they are. */
import { useState, type ReactNode, type Ref } from "react";
import { HELPER_CLASS, SectionCard, Spinner, StatusText, Toggle } from "@cove-extensions/ui-shared";

import type { DeletedFileBehavior, SyncPreviewView } from "../../wire";
import { problemIn, startFailure } from "../../common/lib/run";
import { AsyncRegion } from "../../common/ui/AsyncRegion";
import { DisabledControl } from "../../common/ui/DisabledControl";
import { OutcomeLine, type Outcome } from "../../common/ui/OutcomeLine";
import { InAppLink } from "../../common/ui/PlaceSentence";
import { PortaledConfirm } from "../../common/ui/PortaledConfirm";
import { groupThousands } from "../../common/ui/copy";
import {
  SYNC_ADD_THE_IDS,
  SYNC_ALREADY_IN_WHISPARR,
  SYNC_ALSO_MONITOR,
  SYNC_COUNT,
  SYNC_COUNT_AGAIN,
  SYNC_COUNT_DID_NOT_FINISH,
  SYNC_COUNTED_BEFORE_LAST_SYNC,
  SYNC_IS_COUNTING,
  SYNC_IS_RUNNING,
  SYNC_IS_STARTING,
  SYNC_LAST_DID_NOT_FINISH,
  SYNC_LIBRARY,
  SYNC_MONITORED_MAY_UPGRADE,
  SYNC_NOT_YET_IN_WHISPARR,
  SYNC_ONLY_CHECKS_DELETED_FILES,
  SYNC_RECOUNT_DID_NOT_FINISH,
  SYNC_REGISTERS_THE_SCENES_YOU_OWN,
  SYNC_SHOW_SKIPPED_VIDEOS,
  SYNC_TITLE,
  syncCountedSentence,
  syncCountFinishedSentence,
  syncLastSyncedSentence,
  syncResultSentence,
  syncSkippedLabel,
  syncWithoutAFile,
} from "./syncCopy";
import { hasFailed } from "../changeFailure";
import { describeInstant } from "../relativeTime";
import {
  onlyChecksDeletedFiles,
  skippedVideosHref,
  syncConfirmation,
  syncDisabledReason,
} from "./syncLibrary";
import { SyncCountProgress, SyncRunProgress } from "./SyncProgressBlock";
import { useKeptFocus } from "../useKeptFocus";
import type { UseSyncLibrary } from "./useSyncLibrary";

export function SyncLibrarySection({
  sync,
  now,
  deletedFileBehavior,
  setupReason,
  connectionReason,
}: Readonly<{
  sync: UseSyncLibrary;
  now: number;
  /** As stored. */
  deletedFileBehavior: DeletedFileBehavior;
  setupReason: string | null;
  connectionReason: string | null;
}>) {
  const { counts, preview, counting, progress, recountFailed } = sync;
  const { syncRunning, monitorAlso, lastSyncedAt } = sync;
  const starting = sync.press.kind === "inFlight";
  const [confirming, setConfirming] = useState(false);
  // A run started elsewhere answers the question this dialog asks.
  if (confirming && syncRunning) setConfirming(false);
  // The line under the controls answers the last press, so a count after a run replaces the run's
  // result and a run replaces the count's.
  const [lastPress, setLastPress] = useState<"count" | "sync" | null>(null);
  // A run found by a read replaced no button that was pressed here, so it takes no focus.
  const pressed = syncRunning && (lastPress === "sync" || sync.countMetASync);
  const running = useKeptFocus(pressed, pressed);

  const failed = <CountFailed recount={recountFailed} />;
  const identified = counts !== null && counts.notYetThere + counts.alreadyThere > 0;
  const syncReason =
    counts === null ? null : syncDisabledReason({ setupReason, starting, counting, counts });
  const countFinished =
    lastPress === "count" &&
    !counting &&
    !sync.ownCountStopped &&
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
            reading={null}
            content={counts === null ? null : <Figures counts={counts} />}
            outageNotice={failed}
            failed={failed}
          />

          {setupReason === null && identified && (
            <AlsoMonitor
              checked={monitorAlso}
              onChange={sync.chooseMonitorAlso}
              starting={starting}
            />
          )}

          {counts !== null &&
            syncReason === null &&
            onlyChecksDeletedFiles(counts, monitorAlso) && (
              <p>
                <StatusText kind="muted">{SYNC_ONLY_CHECKS_DELETED_FILES}</StatusText>
              </p>
            )}
        </>
      )}

      <div>
        {!syncRunning && (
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
                showReason={syncReason !== SYNC_IS_COUNTING}
                onClick={() => setConfirming(true)}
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
            {!counting && (
              <Age
                sentence={ageSentence({
                  counts,
                  recountFailed,
                  lastSyncedAt: lastSyncedAt ?? null,
                  lastSyncUnfinished: sync.lastSyncUnfinished,
                  now,
                })}
              />
            )}
          </div>
        )}
        <Answer
          ref={running}
          syncRunning={syncRunning}
          counting={counting}
          counted={countFinished ? syncCountFinishedSentence(counts) : null}
          outcome={outcome}
        />
      </div>
      {syncRunning && <SyncRunProgress progress={progress} />}
      {!syncRunning && counting && progress !== null && <SyncCountProgress progress={progress} />}

      {confirming && counts !== null && (
        <PortaledConfirm
          label={SYNC_LIBRARY}
          message={syncConfirmation(counts, monitorAlso, deletedFileBehavior)}
          destructive={false}
          onConfirm={() => {
            setConfirming(false);
            setLastPress("sync");
            sync.sync();
          }}
          onCancel={() => setConfirming(false)}
        />
      )}
    </SectionCard>
  );
}

function CountFailed({ recount }: Readonly<{ recount: boolean }>) {
  return (
    <p role="alert" className="text-xs">
      <StatusText kind="error">
        {recount ? SYNC_RECOUNT_DID_NOT_FINISH : SYNC_COUNT_DID_NOT_FINISH}
      </StatusText>
    </p>
  );
}

/** What the last press came to, below the buttons. A run replaces them. */
function Answer({
  ref,
  syncRunning,
  counting,
  counted,
  outcome,
}: Readonly<{
  ref: Ref<HTMLDivElement>;
  syncRunning: boolean;
  counting: boolean;
  /** Only read out, because the figures show it. */
  counted: string | null;
  outcome: Outcome | null;
}>) {
  const belowTheButtons = !syncRunning && (counting || outcome !== null);
  return (
    <div className={belowTheButtons ? "mt-4" : undefined}>
      <div ref={ref} tabIndex={-1} role="status" aria-live="polite" className="outline-none">
        {syncRunning && <Busy sentence={SYNC_IS_RUNNING} />}
        {!syncRunning && counting && <Busy sentence={SYNC_IS_COUNTING} />}
        {!syncRunning && counted !== null && <span className="sr-only">{counted}</span>}
      </div>
      <OutcomeLine outcome={outcome} />
    </div>
  );
}

function Busy({ sentence }: Readonly<{ sentence: string }>) {
  return (
    <p className="flex items-center gap-2 text-sm font-medium text-foreground">
      <Spinner className="h-4 w-4 shrink-0 text-accent" />
      <span className="min-w-0">{sentence}</span>
    </p>
  );
}

function syncOutcome({ press, run }: UseSyncLibrary): Outcome | null {
  if (hasFailed(press)) return startFailure(press);
  return run === null || run.kind === "underWay"
    ? null
    : { mark: problemIn(run) ?? "done", sentence: syncResultSentence(run.line) };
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

function ageSentence({
  counts,
  recountFailed,
  lastSyncedAt,
  lastSyncUnfinished,
  now,
}: {
  counts: SyncPreviewView | null;
  recountFailed: boolean;
  lastSyncedAt: string | null;
  lastSyncUnfinished: boolean;
  now: number;
}): string | null {
  if (lastSyncUnfinished) return SYNC_LAST_DID_NOT_FINISH;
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
    // Three columns on a narrow page leave each label a word wide.
    <div className="grid grid-cols-1 gap-4 sm:grid-cols-3">
      <Figure label={SYNC_NOT_YET_IN_WHISPARR} value={counts.notYetThere} />
      <Figure label={SYNC_ALREADY_IN_WHISPARR} value={counts.alreadyThere}>
        {counts.withNoFileRecorded === 0 ? null : syncWithoutAFile(counts.withNoFileRecorded)}
      </Figure>
      <Figure label={syncSkippedLabel(counts.source)} value={counts.skipped}>
        {counts.skipped === 0 ? null : (
          <>
            <InAppLink href={skippedVideosHref(counts.endpoint)}>
              {SYNC_SHOW_SKIPPED_VIDEOS}
            </InAppLink>
            <span className="mt-1 block">{SYNC_ADD_THE_IDS}</span>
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
