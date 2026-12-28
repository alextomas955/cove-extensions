import { useRef, useState } from "react";
import { ChevronDown } from "lucide-react";
import { ProgressBar } from "@cove-extensions/ui-shared";

import type { QualityProfileChoice, SceneDetailView, SceneDownload } from "../wire";
import { Notice } from "../common/ui/Notice";
import { QualityProfilePanel } from "../common/ui/QualityProfilePanel";
import { DOWNLOAD_STAGE, nameWithReason, QUALITY_PROFILE } from "../common/ui/copy";
import {
  SCENE_FACT_QUALITY,
  SCENE_FACT_UPGRADES,
  SCENE_PROFILE_CHANGE,
  sceneProfileControl,
  sceneProfileExplanation,
} from "./sceneCopy";
import { downloadNotice } from "./sceneControlLogic";

export function Download({ download }: Readonly<{ download: SceneDownload }>) {
  const blocked = downloadNotice(download);
  return blocked === null ? (
    <DownloadProgress download={download} />
  ) : (
    <Notice tone="problem" text={blocked} />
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

interface ProfileChange {
  /** Why it cannot be changed now, or null when it can. */
  readonly reason: string | null;
  readonly onChoose: (profile: QualityProfileChoice) => void;
}

export function SceneFacts({
  view,
  profileChange,
}: Readonly<{
  view: SceneDetailView;
  /** Null draws the profile as text. */
  profileChange: ProfileChange | null;
}>) {
  const facts = (
    [
      [SCENE_FACT_QUALITY, view.qualityName],
      [QUALITY_PROFILE, view.qualityProfileName],
      [SCENE_FACT_UPGRADES, view.cutoffName],
    ] as const
  ).flatMap(([label, named]) => (named === null ? [] : [{ label, named }]));

  if (facts.length === 0) return null;

  return (
    <dl className="space-y-2">
      {facts.map((fact) => (
        <div key={fact.label} className="flex items-center gap-3 text-sm">
          <dt className="text-secondary">{fact.label}</dt>
          {/* A name from Whisparr has no length bound. */}
          {fact.label === QUALITY_PROFILE && profileChange !== null ? (
            <dd className="flex min-w-0 flex-1 justify-end">
              <ProfileControl name={fact.named} view={view} {...profileChange} />
            </dd>
          ) : (
            <dd className="min-w-0 flex-1 truncate text-right text-foreground" title={fact.named}>
              {fact.named}
            </dd>
          )}
        </div>
      ))}
    </dl>
  );
}

function ProfileControl({
  name,
  view,
  reason,
  onChoose,
}: Readonly<{ name: string; view: SceneDetailView }> & ProfileChange) {
  const [open, setOpen] = useState(false);
  const button = useRef<HTMLButtonElement>(null);
  const label = sceneProfileControl(name);

  return (
    <>
      <button
        ref={button}
        type="button"
        aria-haspopup="menu"
        aria-expanded={open}
        aria-disabled={reason === null ? undefined : "true"}
        aria-label={reason === null ? label : nameWithReason(label, reason)}
        title={
          reason === null ? SCENE_PROFILE_CHANGE : nameWithReason(SCENE_PROFILE_CHANGE, reason)
        }
        className="-mr-1 inline-flex min-w-0 items-center gap-1 rounded px-1 text-foreground hover:text-accent focus:outline-none focus:ring-2 focus:ring-accent aria-disabled:opacity-60"
        onClick={() => {
          if (reason === null) setOpen(!open);
        }}
      >
        <span className="truncate">{name}</span>
        <ChevronDown className="h-3.5 w-3.5 shrink-0 text-secondary" aria-hidden="true" />
      </button>
      {open && (
        <QualityProfilePanel
          explanation={sceneProfileExplanation(view.qualityName !== null)}
          chosenId={view.qualityProfileId}
          anchor={button}
          onChoose={(profile) => {
            setOpen(false);
            if (profile !== null) onChoose(profile);
          }}
        />
      )}
    </>
  );
}
