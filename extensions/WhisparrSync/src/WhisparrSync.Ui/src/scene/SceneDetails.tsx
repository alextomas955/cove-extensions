/** What Whisparr says of a scene's download and of its file. */
import { ProgressBar } from "@cove-extensions/ui-shared";

import type { SceneDetailView, SceneDownload } from "../wire";
import { Notice } from "../common/ui/Notice";
import { DOWNLOAD_STAGE } from "../common/ui/copy";
import { SCENE_FACT_PROFILE, SCENE_FACT_QUALITY, SCENE_FACT_UPGRADES } from "./sceneCopy";
import { downloadNotice } from "./sceneControlLogic";

export function Download({
  download,
  coveLinks,
}: Readonly<{ download: SceneDownload; coveLinks: boolean }>) {
  const blocked = downloadNotice(download);
  return blocked === null ? (
    <DownloadProgress download={download} />
  ) : (
    <Notice tone="problem" text={blocked} coveLinks={coveLinks} />
  );
}

function DownloadProgress({ download }: Readonly<{ download: SceneDownload }>) {
  const stage = DOWNLOAD_STAGE[download.stage];
  return (
    <div className="space-y-2">
      <div className="flex items-center justify-between gap-3 text-sm text-foreground">
        <span>{stage}</span>
        {download.percent !== null && <span>{`${String(download.percent)}%`}</span>}
      </div>
      {download.percent !== null && <ProgressBar percent={download.percent} label={stage} />}
    </div>
  );
}

export function SceneFacts({ view }: Readonly<{ view: SceneDetailView }>) {
  const facts = (
    [
      [SCENE_FACT_QUALITY, view.qualityName],
      [SCENE_FACT_PROFILE, view.qualityProfileName],
      [SCENE_FACT_UPGRADES, view.cutoffName],
    ] as const
  ).flatMap(([label, named]) => (named === null ? [] : [{ label, named }]));

  if (facts.length === 0) return null;

  return (
    <dl className="space-y-2">
      {facts.map((fact) => (
        <div key={fact.label} className="flex items-center gap-3 text-sm">
          <dt className="text-secondary">{fact.label}</dt>
          {/* An instance-supplied name has no length bound, so it truncates and carries the whole
              of itself in the title. */}
          <dd className="min-w-0 flex-1 truncate text-right text-foreground" title={fact.named}>
            {fact.named}
          </dd>
        </div>
      ))}
    </dl>
  );
}
