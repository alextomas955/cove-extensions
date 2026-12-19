/**
 * How much of the library Whisparr already knows about, and the control that finds out.
 *
 * No progress readout here. Cove's job list is the progress surface. Of a job-status read, only
 * whether the run failed reaches this component.
 */
import { useState, type ReactNode } from "react";
import { createPortal } from "react-dom";
import { SectionCard, Spinner, StatusText } from "@cove-extensions/ui-shared";

import type { SyncPreviewView } from "../wire";
import { AsyncRegion } from "../common/ui/AsyncRegion";
import { DisabledControl } from "../common/ui/DisabledControl";
import { DisabledToggle } from "../common/ui/DisabledToggle";
import { RUN_WAS_NOT_STARTED, SETUP_COULD_NOT_BE_READ, groupThousands } from "../common/ui/copy";
import {
  SYNC_AFTER_SETUP,
  SYNC_ALREADY_IN_WHISPARR,
  SYNC_ALREADY_RUNNING,
  SYNC_ALSO_MONITOR,
  SYNC_COUNTING,
  SYNC_COUNT_DID_NOT_FINISH,
  SYNC_DID_NOT_FINISH,
  SYNC_LIBRARY,
  SYNC_MONITORED_MAY_UPGRADE,
  SYNC_NOTHING_COUNTED_YET,
  SYNC_NOT_YET_IN_WHISPARR,
  SYNC_RECOUNT_DID_NOT_FINISH,
  SYNC_REGISTERS_THE_SCENES_YOU_OWN,
  SYNC_SHOW_SKIPPED_VIDEOS,
  SYNC_TITLE,
  syncCountedSentence,
  syncLastSyncedSentence,
  syncNoFileRecordedSentence,
  syncSkippedLabel,
  syncSkippedReason,
} from "./settingsCopy";
import type { AsyncRegionState } from "../common/ui/asyncRegionLogic";
import { ConfirmDialog } from "@cove/runtime/components";
import { describeInstant } from "./relativeTimeLogic";
import {
  countControl,
  monitorToggleReason,
  skippedVideosHref,
  syncConfirmation,
  syncDisabledReason,
  type SyncControlState,
} from "./syncLibraryLogic";

export interface SyncLibrarySectionProps {
  counts: SyncPreviewView | null;
  preview: AsyncRegionState;
  counting: boolean;
  /** Whether the count the last sync took when it ended did not finish. */
  recountFailed: boolean;
  /** The instant the counts' age is measured against. */
  now: number;
  onCount: () => void;
  /** Why nothing can be sent while a setup check fails, or null once every check passed. */
  setupReason: string | null;
  /** Why Whisparr cannot be reached for a count, or null once the connection check passed. */
  connectionReason: string | null;
  /** Whether a library sync is already in flight. */
  syncRunning: boolean;
  /** Whether the run this page started stopped with a status other than completed. */
  runFailed: boolean;
  /** When a library run last finished, or null where none has. */
  lastSyncedAt: string | null;
  /** Whether the enqueue request itself is in flight. */
  starting: boolean;
  /** Whether the enqueue was refused, in which case nothing was changed. */
  refused: boolean;
  monitorAlso: boolean;
  onMonitorAlso: (checked: boolean) => void;
  onSync: () => void;
}

export function SyncLibrarySection({
  counts,
  preview,
  counting,
  recountFailed,
  now,
  onCount,
  setupReason,
  connectionReason,
  syncRunning,
  runFailed,
  lastSyncedAt,
  starting,
  refused,
  monitorAlso,
  onMonitorAlso,
  onSync,
}: Readonly<SyncLibrarySectionProps>) {
  const control = countControl({
    counting,
    hasResult: counts !== null,
    syncRunning,
    connectionReason,
  });
  const lastSynced = lastSyncedAt === null ? null : describeInstant(lastSyncedAt, now);
  const [confirming, setConfirming] = useState(false);

  const state: SyncControlState = {
    setupReason,
    syncRunning,
    starting,
    counting,
    counts,
    monitorAlso,
  };
  const failure = recountFailed ? SYNC_RECOUNT_DID_NOT_FINISH : SYNC_COUNT_DID_NOT_FINISH;
  const syncReason = syncDisabledReason(state);
  const syncOffered = setupReason === null && counts !== null;
  const identified = counts !== null && counts.notYetThere + counts.alreadyThere > 0;

  return (
    <SectionCard title={SYNC_TITLE} description={SYNC_REGISTERS_THE_SCENES_YOU_OWN}>
      <div className="space-y-3">
        <AsyncRegion
          state={preview}
          reading={
            <div className="flex items-center gap-3">
              <Spinner />
              <StatusText kind="muted">{SYNC_COUNTING}</StatusText>
            </div>
          }
          content={counts === null ? null : <Counts counts={counts} now={now} />}
          empty={
            <StatusText kind="muted">
              {syncRunning ? SYNC_ALREADY_RUNNING : SYNC_NOTHING_COUNTED_YET}
            </StatusText>
          }
          outageNotice={<StatusText kind="error">{failure}</StatusText>}
          failed={<StatusText kind="error">{failure}</StatusText>}
        />
      </div>

      {syncOffered && identified ? (
        <DisabledToggle
          label={SYNC_ALSO_MONITOR}
          helper={SYNC_MONITORED_MAY_UPGRADE}
          checked={monitorAlso}
          onChange={onMonitorAlso}
          reason={monitorToggleReason(state)}
        />
      ) : null}

      <div className="flex flex-wrap items-center gap-3" aria-busy={counting}>
        <DisabledControl
          name={control.name}
          variant="ghost"
          reason={control.reason}
          onClick={onCount}
        />
        {syncOffered ? (
          <DisabledControl
            name={SYNC_LIBRARY}
            variant="primary"
            reason={syncReason}
            onClick={() => {
              setConfirming(true);
            }}
          />
        ) : null}
        {/* The control's own name already carries the reason, so it is announced once. */}
        {!syncOffered || syncReason === null ? null : (
          <span aria-hidden="true">
            <StatusText kind="muted">{syncReason}</StatusText>
          </span>
        )}
        {setupReason === null ? null : (
          <StatusText kind="muted">
            {setupReason === SETUP_COULD_NOT_BE_READ ? setupReason : SYNC_AFTER_SETUP}
          </StatusText>
        )}
        {runFailed ? <StatusText kind="error">{SYNC_DID_NOT_FINISH}</StatusText> : null}
        {refused ? <StatusText kind="error">{RUN_WAS_NOT_STARTED}</StatusText> : null}
        {lastSynced === null ? null : (
          <StatusText kind="muted">{syncLastSyncedSentence(lastSynced)}</StatusText>
        )}
      </div>

      {!confirming || counts === null
        ? null
        : // Portaled to the document body. Otherwise an ancestor of this tab becomes the containing
          // block of a dialog positioned against the viewport, and clips it to the settings column.
          createPortal(
            <ConfirmDialog
              open
              // The host defaults this to true and paints the confirm button red. Registering
              // scenes deletes nothing and starts no download, so red would be wrong.
              destructive={false}
              title={SYNC_LIBRARY}
              confirmLabel={SYNC_LIBRARY}
              message={syncConfirmation(counts, counts.source, monitorAlso)}
              onConfirm={() => {
                setConfirming(false);
                onSync();
              }}
              onCancel={() => {
                setConfirming(false);
              }}
            />,
            document.body,
          )}
    </SectionCard>
  );
}

function Counts({ counts, now }: Readonly<{ counts: SyncPreviewView; now: number }>) {
  const age = describeInstant(counts.countedAt, now);
  const note = [
    age === null ? null : syncCountedSentence(age),
    counts.skipped === 0 ? null : syncSkippedReason(counts.source),
  ]
    .filter((sentence) => sentence !== null)
    .join(" ");

  return (
    <>
      <div className="grid grid-cols-1 gap-3 md:grid-cols-3">
        <Figure label={SYNC_NOT_YET_IN_WHISPARR} value={counts.notYetThere} />
        <Figure label={SYNC_ALREADY_IN_WHISPARR} value={counts.alreadyThere}>
          {counts.withNoFileRecorded === 0
            ? null
            : syncNoFileRecordedSentence(counts.withNoFileRecorded)}
        </Figure>
        <Figure label={syncSkippedLabel(counts.source)} value={counts.skipped}>
          {counts.skipped === 0 ? null : (
            <a href={skippedVideosHref(counts.endpoint)} className="text-accent hover:underline">
              {SYNC_SHOW_SKIPPED_VIDEOS}
            </a>
          )}
        </Figure>
      </div>

      {note === "" ? null : (
        <div>
          <StatusText kind="muted">{note}</StatusText>
        </div>
      )}
    </>
  );
}

function Figure({
  label,
  value,
  children,
}: Readonly<{ label: string; value: number; children?: ReactNode }>) {
  return (
    <div className="rounded-xl border border-border bg-card px-4 py-3">
      <p className="text-sm text-secondary">{label}</p>
      <p className="text-2xl font-semibold text-foreground">{groupThousands(value)}</p>
      <p className="text-xs text-secondary">{children}</p>
    </div>
  );
}
