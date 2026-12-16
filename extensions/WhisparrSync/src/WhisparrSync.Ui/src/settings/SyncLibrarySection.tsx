/**
 * How much of the library Whisparr already knows about, and the control that finds out.
 *
 * No progress readout here. Cove's job list is the progress surface, and nothing from a job-status
 * read reaches this component.
 */
import { useState } from "react";
import { createPortal } from "react-dom";
import { SectionCard, Spinner, StatusText } from "@cove-extensions/ui-shared";

import type { SyncPreviewView } from "../wire";
import { AsyncRegion } from "../common/ui/AsyncRegion";
import { DisabledControl } from "../common/ui/DisabledControl";
import { DisabledToggle } from "../common/ui/DisabledToggle";
import { RUN_WAS_NOT_STARTED, groupThousands } from "../common/ui/copy";
import {
  SYNC_ALREADY_IN_WHISPARR,
  SYNC_ALSO_MONITOR,
  SYNC_COUNTING,
  SYNC_COUNTS_AGAIN_WHEN_IT_ENDS,
  SYNC_COUNT_DID_NOT_FINISH,
  SYNC_LIBRARY,
  SYNC_LINK_AFTER_SCAN,
  SYNC_LINK_AFTER_SCAN_HELPER,
  SYNC_MONITORED_MAY_UPGRADE,
  SYNC_NO_FILE_RECORDED,
  SYNC_NOTHING_COUNTED_YET,
  SYNC_NOT_YET_IN_WHISPARR,
  SYNC_RECOUNT_DID_NOT_FINISH,
  SYNC_REGISTERS_THE_SCENES_YOU_OWN,
  SYNC_RUNS_IN_THE_JOB_DRAWER,
  SYNC_TITLE,
  syncCountedSentence,
  syncLastSyncedSentence,
  syncShowSkippedVideos,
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
  /** The page's own reason nothing here can act on the stored connection, or null. */
  sharedReason: string | null;
  /** Why Whisparr cannot be reached for a count, or null once the connection check passed. */
  connectionReason: string | null;
  /** Whether a library sync is already in flight. */
  syncRunning: boolean;
  /** When a library run last finished, or null where none has. */
  lastSyncedAt: string | null;
  /** Whether the enqueue request itself is in flight. */
  starting: boolean;
  started: boolean;
  /** Whether the enqueue was refused, in which case nothing was changed. */
  refused: boolean;
  monitorAlso: boolean;
  onMonitorAlso: (checked: boolean) => void;
  onSync: () => void;
  /** The stored choice to link what each Cove scan adds, null until the settings have arrived. */
  linkAfterScan: boolean | null;
  onLinkAfterScan: (checked: boolean) => void;
}

export function SyncLibrarySection({
  counts,
  preview,
  counting,
  recountFailed,
  now,
  onCount,
  setupReason,
  sharedReason,
  connectionReason,
  syncRunning,
  lastSyncedAt,
  starting,
  started,
  refused,
  monitorAlso,
  onMonitorAlso,
  onSync,
  linkAfterScan,
  onLinkAfterScan,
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
    sharedReason,
    syncRunning,
    starting,
    counting,
    counts,
    monitorAlso,
  };
  const failure = recountFailed ? SYNC_RECOUNT_DID_NOT_FINISH : SYNC_COUNT_DID_NOT_FINISH;
  const syncReason = syncDisabledReason(state);

  return (
    <SectionCard title={SYNC_TITLE} description={SYNC_REGISTERS_THE_SCENES_YOU_OWN}>
      <div
        className="space-y-2 rounded-xl border border-border bg-card px-3 py-2"
        aria-busy={counting}
      >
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
              {syncRunning ? SYNC_COUNTS_AGAIN_WHEN_IT_ENDS : SYNC_NOTHING_COUNTED_YET}
            </StatusText>
          }
          outageNotice={<StatusText kind="error">{failure}</StatusText>}
          failed={<StatusText kind="error">{failure}</StatusText>}
        />
      </div>

      <div className="flex items-center gap-3">
        <DisabledControl
          name={control.name}
          variant="ghost"
          reason={control.reason}
          onClick={onCount}
        />
        {counting ? <Spinner /> : null}
      </div>

      {/* Running the sync is a different subject from counting what it would do, so a hairline
          closes the counts above rather than spacing alone. */}
      <div className="space-y-4 border-t border-border pt-4">
        <DisabledToggle
          label={SYNC_ALSO_MONITOR}
          helper={SYNC_MONITORED_MAY_UPGRADE}
          checked={monitorAlso}
          onChange={onMonitorAlso}
          reason={monitorToggleReason(state)}
        />

        <div className="space-y-2">
          <div className="flex items-center gap-3">
            <DisabledControl
              name={SYNC_LIBRARY}
              variant="primary"
              reason={syncReason}
              onClick={() => {
                setConfirming(true);
              }}
            />
          </div>

          {refused ? <StatusText kind="error">{RUN_WAS_NOT_STARTED}</StatusText> : null}
          {started && !refused ? (
            <StatusText kind="muted">{SYNC_RUNS_IN_THE_JOB_DRAWER}</StatusText>
          ) : null}
          {lastSynced === null ? null : (
            <StatusText kind="muted">{syncLastSyncedSentence(lastSynced)}</StatusText>
          )}
        </div>
      </div>

      {/* A stored setting the save bar writes, unlike the run above, so it stands apart. */}
      <div className="border-t border-border pt-4">
        <DisabledToggle
          label={SYNC_LINK_AFTER_SCAN}
          helper={SYNC_LINK_AFTER_SCAN_HELPER}
          checked={linkAfterScan ?? false}
          onChange={onLinkAfterScan}
          reason={sharedReason}
        />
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
              message={syncConfirmation(counts, monitorAlso)}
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

  return (
    <div className="space-y-2">
      <CountRow label={SYNC_NOT_YET_IN_WHISPARR} value={counts.notYetThere} />
      <CountRow label={SYNC_ALREADY_IN_WHISPARR} value={counts.alreadyThere} />
      <CountRow label={SYNC_NO_FILE_RECORDED} value={counts.withNoFileRecorded} />
      <CountRow
        label={syncSkippedLabel(counts.source)}
        value={counts.skipped}
        list={
          counts.skipped === 0
            ? undefined
            : {
                href: skippedVideosHref(counts.endpoint),
                name: syncShowSkippedVideos(counts.skipped),
              }
        }
      />

      <StatusText kind="muted">
        {age === null ? syncSkippedReason(counts.source) : syncCountedSentence(age, counts.source)}
      </StatusText>
    </div>
  );
}

/** A count row; `list` makes the figure a link to the videos it counts. */
function CountRow({
  label,
  value,
  list,
}: Readonly<{ label: string; value: number; list?: { href: string; name: string } }>) {
  return (
    <div className="flex items-baseline justify-between gap-2">
      <span className="min-w-0 text-sm text-secondary">{label}</span>
      {list === undefined ? (
        <span className="shrink-0 text-sm font-semibold text-foreground">
          {groupThousands(value)}
        </span>
      ) : (
        <a
          href={list.href}
          aria-label={list.name}
          title={list.name}
          className="shrink-0 text-sm font-semibold text-accent hover:underline"
        >
          {groupThousands(value)}
        </a>
      )}
    </div>
  );
}
