/** How far a sync or a count is. The status line above it is the caller's, and the only part announced. */
import { HELPER_CLASS, ProgressBar } from "@cove-extensions/ui-shared";

import type { SyncProgress } from "../../wire";
import { Mark } from "../../common/ui/MarkedLine";
import { PlaceSentence } from "../../common/ui/PlaceSentence";
import {
  SYNC_COUNT_PROGRESS,
  SYNC_IS_A_JOB_TOO,
  SYNC_IS_FINISHING,
  SYNC_PROGRESS,
  SYNC_TIME_LEFT_UNKNOWN,
  SYNC_YOU_CAN_LEAVE,
  syncCountIsShort,
  syncCountMovesInSteps,
  syncScenesCounted,
  syncScenesDone,
  syncScenesFailed,
  syncScenesFailedSoFar,
  syncTimeLeft,
} from "./syncCopy";

export function SyncRunProgress({ progress }: Readonly<{ progress: SyncProgress | null }>) {
  return (
    <div className="max-w-3xl space-y-3">
      {progress !== null && <RunSoFar progress={progress} />}
      <div className="space-y-1">
        <p className="text-sm text-secondary">{SYNC_YOU_CAN_LEAVE}</p>
        <p className={HELPER_CLASS}>
          <PlaceSentence sentence={SYNC_IS_A_JOB_TOO} />
        </p>
      </div>
    </div>
  );
}

function RunSoFar({ progress }: Readonly<{ progress: SyncProgress }>) {
  const { scenesDone, scenesTotal, scenesFailed, secondsLeft } = progress;
  const everySceneIsDone = scenesDone === scenesTotal;
  return (
    <>
      <Bar
        label={SYNC_PROGRESS}
        progress={progress}
        sentence={syncScenesDone(scenesDone, scenesTotal)}
      />
      <TimeLeft everySceneIsDone={everySceneIsDone} secondsLeft={secondsLeft} />
      {scenesFailed > 0 && (
        <p className="flex items-start gap-2 text-sm text-foreground">
          <Mark mark="problem" className="mt-0.5 h-4 w-4 shrink-0" />
          <span className="min-w-0">
            {everySceneIsDone
              ? syncScenesFailed(scenesFailed)
              : syncScenesFailedSoFar(scenesFailed)}
          </span>
        </p>
      )}
    </>
  );
}

function TimeLeft({
  everySceneIsDone,
  secondsLeft,
}: Readonly<{ everySceneIsDone: boolean; secondsLeft: number | null }>) {
  if (everySceneIsDone) return <p className="text-sm text-secondary">{SYNC_IS_FINISHING}</p>;
  if (secondsLeft === null)
    return <p className="text-sm text-secondary">{SYNC_TIME_LEFT_UNKNOWN}</p>;
  return <p className="text-sm text-foreground">{syncTimeLeft(secondsLeft)}</p>;
}

export function SyncCountProgress({ progress }: Readonly<{ progress: SyncProgress }>) {
  const { scenesDone, scenesTotal, scenesPerStep } = progress;
  // A bar that moves once would stand at 0% until the count ends.
  if (scenesTotal <= scenesPerStep)
    return <p className="text-sm text-secondary">{syncCountIsShort(scenesTotal)}</p>;
  return (
    <div className="max-w-3xl space-y-3">
      <Bar
        label={SYNC_COUNT_PROGRESS}
        progress={progress}
        sentence={syncScenesCounted(scenesDone, scenesTotal)}
      />
      <p className={HELPER_CLASS}>{syncCountMovesInSteps(scenesPerStep)}</p>
    </div>
  );
}

function Bar({
  label,
  progress,
  sentence,
}: Readonly<{ label: string; progress: SyncProgress; sentence: string }>) {
  const percent = Math.floor((progress.scenesDone * 100) / progress.scenesTotal);
  return (
    <div className="space-y-2">
      <div className="flex items-baseline justify-between gap-3 text-sm">
        <p className="min-w-0 text-foreground tabular-nums">{sentence}</p>
        <p className="shrink-0 text-secondary tabular-nums">{`${String(percent)}%`}</p>
      </div>
      <ProgressBar percent={percent} label={label} valueText={sentence} />
    </div>
  );
}
