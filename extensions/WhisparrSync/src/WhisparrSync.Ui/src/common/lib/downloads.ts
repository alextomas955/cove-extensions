import type { SceneDownload, SceneDownloadStage } from "../../wire";

const RUNNING_STAGES: ReadonlySet<SceneDownloadStage> = new Set([
  "queued",
  "pending",
  "paused",
  "downloading",
  "warning",
]);

export function removableIn(downloads: readonly SceneDownload[]): readonly SceneDownload[] {
  return downloads.filter(({ canBeRemoved }) => canBeRemoved);
}

/** An account that may not remove a download is not told which ones run, so their stage says it. */
export function runningIn(downloads: readonly SceneDownload[]): readonly SceneDownload[] {
  const removable = removableIn(downloads);
  return removable.length > 0
    ? removable
    : downloads.filter(({ stage }) => RUNNING_STAGES.has(stage));
}
