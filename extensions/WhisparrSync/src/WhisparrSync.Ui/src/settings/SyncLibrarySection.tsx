/**
 * How much of the library Whisparr already knows about, and the control that finds out.
 *
 * No progress readout here. Cove's job list is the progress surface. Of a job-status read, only
 * whether the run failed reaches this component.
 */
import { useState, type ReactNode } from "react";
import {
  HELPER_CLASS,
  SectionCard,
  Spinner,
  StatusText,
  Toggle,
  type StatusKind,
} from "@cove-extensions/ui-shared";

import type { SyncPreviewView } from "../wire";
import { AsyncRegion } from "../common/ui/AsyncRegion";
import { DisabledControl } from "../common/ui/DisabledControl";
import { OutcomeLine } from "../common/ui/OutcomeLine";
import { InAppLink, PlaceSentence } from "../common/ui/PlaceSentence";
import { PortaledConfirm } from "../common/ui/PortaledConfirm";
import { RUN_WAS_NOT_STARTED, groupThousands } from "../common/ui/copy";
import { OFF_SCREEN } from "../common/ui/offScreen";
import { EMPTY_STATE_CLASS } from "../common/ui/textRoles";
import {
  SYNC_ALREADY_IN_WHISPARR,
  SYNC_ALREADY_RUNNING,
  SYNC_ALSO_MONITOR,
  SYNC_COUNT_DID_NOT_FINISH,
  SYNC_COUNTED_BEFORE_LAST_SYNC,
  SYNC_DID_NOT_FINISH,
  SYNC_IS_COUNTING,
  SYNC_LIBRARY,
  SYNC_MONITORED_MAY_UPGRADE,
  SYNC_NOTHING_COUNTED_YET,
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
import type { AsyncRegionState } from "../common/ui/asyncRegionLogic";
import { describeInstant } from "./relativeTimeLogic";
import {
  countControl,
  monitorToggleReason,
  skippedVideosHref,
  syncConfirmation,
  syncDisabledReason,
  type SyncControlState,
} from "./syncLibraryLogic";
import type { SyncRunResult } from "./useSyncLibrary";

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
  /** What the run this page started reported when it completed, or null. */
  runResult: SyncRunResult | null;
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
  runResult,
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
  // The line under the controls answers the last press, so a count after a run replaces the run's
  // result and a run replaces the count's.
  const [lastPress, setLastPress] = useState<"count" | "sync" | null>(null);

  const state: SyncControlState = {
    setupReason,
    syncRunning,
    starting,
    counting,
    counts,
    monitorAlso,
  };
  const failure = recountFailed ? SYNC_RECOUNT_DID_NOT_FINISH : SYNC_COUNT_DID_NOT_FINISH;
  const identified = counts !== null && counts.notYetThere + counts.alreadyThere > 0;
  const toggleReason = monitorToggleReason(state);
  const syncReason = syncDisabledReason(state);

  let outcome: { kind: StatusKind; sentence: string | null } = { kind: "muted", sentence: null };
  if (lastPress === "count") {
    if (!counting && counts !== null && preview.status === "content" && !preview.outage)
      outcome = { kind: "muted", sentence: syncCountFinishedSentence(counts) };
  } else if (refused) outcome = { kind: "error", sentence: RUN_WAS_NOT_STARTED };
  else if (runFailed) outcome = { kind: "error", sentence: SYNC_DID_NOT_FINISH };
  else if (runResult !== null)
    outcome = {
      kind: runResult.partial ? "warning" : "success",
      sentence: syncResultSentence(runResult.summary),
    };

  return (
    <SectionCard title={SYNC_TITLE} description={SYNC_REGISTERS_THE_SCENES_YOU_OWN}>
      <div className="space-y-3">
        <AsyncRegion
          state={preview}
          reading={
            <div className="flex items-center gap-3">
              <Spinner />
              <StatusText kind="muted">{SYNC_IS_COUNTING}</StatusText>
            </div>
          }
          content={
            counts === null ? null : (
              <Counts counts={counts} now={now} beforeLastSync={recountFailed} />
            )
          }
          // While a run takes the counts again, the line under the controls says so.
          empty={
            syncRunning ? null : <p className={EMPTY_STATE_CLASS}>{SYNC_NOTHING_COUNTED_YET}</p>
          }
          outageNotice={<StatusText kind="error">{failure}</StatusText>}
          failed={<StatusText kind="error">{failure}</StatusText>}
        />
      </div>

      {setupReason === null && identified ? (
        // The reason goes off-screen inside the switch's own label as well as on a hover title,
        // which reaches a pointer alone. A `<button>` is labelable, so the label's text in order is
        // the switch's accessible name.
        <div title={toggleReason ?? undefined}>
          <Toggle
            label={
              toggleReason === null ? (
                SYNC_ALSO_MONITOR
              ) : (
                <>
                  {SYNC_ALSO_MONITOR}
                  <span style={OFF_SCREEN}>{toggleReason}</span>
                </>
              )
            }
            helper={SYNC_MONITORED_MAY_UPGRADE}
            checked={monitorAlso}
            onChange={onMonitorAlso}
            disabled={toggleReason !== null}
          />
        </div>
      ) : null}

      <div className="flex flex-wrap items-center gap-3" aria-busy={counting || starting}>
        <DisabledControl
          name={control.name}
          variant="ghost"
          reason={control.reason}
          onClick={() => {
            setLastPress("count");
            onCount();
          }}
        />
        <DisabledControl
          name={SYNC_LIBRARY}
          variant="primary"
          reason={syncReason}
          busy={starting}
          // A count or a run in flight is already stated in the card, once.
          showReason={syncReason !== SYNC_IS_COUNTING && syncReason !== SYNC_ALREADY_RUNNING}
          onClick={() => {
            setConfirming(true);
          }}
        />
      </div>
      <OutcomeLine kind={outcome.kind} sentence={outcome.sentence} />
      {syncRunning ? (
        <div className="flex items-center gap-3">
          <Spinner />
          <StatusText kind="muted">
            <PlaceSentence sentence={SYNC_ALREADY_RUNNING} />
          </StatusText>
        </div>
      ) : lastSynced === null ? null : (
        <p>
          <StatusText kind="muted">{syncLastSyncedSentence(lastSynced)}</StatusText>
        </p>
      )}

      {!confirming || counts === null ? null : (
        <PortaledConfirm
          label={SYNC_LIBRARY}
          message={syncConfirmation(counts, counts.source, monitorAlso)}
          // With monitoring on, Whisparr may download upgrades for the scenes it marks.
          destructive={monitorAlso}
          onConfirm={() => {
            setConfirming(false);
            setLastPress("sync");
            onSync();
          }}
          onCancel={() => {
            setConfirming(false);
          }}
        />
      )}
    </SectionCard>
  );
}

function Counts({
  counts,
  now,
  beforeLastSync,
}: Readonly<{ counts: SyncPreviewView; now: number; beforeLastSync: boolean }>) {
  const age = describeInstant(counts.countedAt, now);
  let note: string | null = age === null ? null : syncCountedSentence(age);
  if (beforeLastSync) note = SYNC_COUNTED_BEFORE_LAST_SYNC;

  return (
    <>
      {/* One row per figure on a narrow page, where three columns leave each label a word wide. */}
      <div className="grid grid-cols-1 gap-2 sm:grid-cols-3">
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

      {note === null ? null : (
        <p>
          <StatusText kind="muted">{note}</StatusText>
        </p>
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
    <div className="min-w-0 rounded-xl border border-border bg-card px-4 py-3">
      {/* A label wider than the column puts the value on the next line, as in Cove's metric card. */}
      <div className="flex flex-wrap items-baseline justify-between gap-x-3 gap-y-2">
        <p className="text-xs uppercase tracking-[0.16em] text-muted sm:w-full">{label}</p>
        <p className="text-xl font-semibold text-foreground sm:text-2xl">{groupThousands(value)}</p>
      </div>
      {children === null || children === undefined ? null : (
        <p className={`mt-1 ${HELPER_CLASS}`}>{children}</p>
      )}
    </div>
  );
}
