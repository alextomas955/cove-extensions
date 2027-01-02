import { useRef, useState } from "react";
import { ChevronDown, Film, TriangleAlert } from "lucide-react";
import { hueColor, ProgressBar, useLightScheme } from "@cove-extensions/ui-shared";

import type { QualityProfileChoice, SceneDetailView, SceneDownload } from "../wire";
import { Notice } from "../common/ui/Notice";
import { QualityProfilePanel } from "../common/ui/QualityProfilePanel";
import { reach } from "../common/ui/reach";
import { DOWNLOAD_STAGE, nameWithReason, QUALITY_PROFILE } from "../common/ui/copy";
import {
  downloadPlace,
  FACT_TYPE,
  SCENE_FACT_FINGERPRINT,
  SCENE_FACT_QUALITY,
  SCENE_FACT_UPGRADES,
  SCENE_FINGERPRINT_DIFFERS,
  SCENE_PROFILE_CHANGE,
  sceneProfileControl,
  sceneProfileExplanation,
  TYPE_MOVIE,
} from "./sceneCopy";
import { downloadNotice } from "./sceneControls";

/** The downloads that need the user stand first. */
export function Downloads({ downloads }: Readonly<{ downloads: readonly SceneDownload[] }>) {
  const notices = downloads.map(downloadNotice).filter((notice) => notice !== null);
  const goingOn = downloads.filter((download) => downloadNotice(download) === null);
  // Nothing in the answer tells two downloads of one scene apart, so each is drawn by its place.
  return (
    <>
      {notices.map((notice, index) => (
        <Notice
          key={index} // NOSONAR
          tone="problem"
          text={notice}
        />
      ))}
      {goingOn.length > 0 && (
        <div className="space-y-3">
          {goingOn.map((download, index) => (
            <DownloadProgress
              key={index} // NOSONAR
              download={download}
              place={goingOn.length === 1 ? null : downloadPlace(index + 1, goingOn.length)}
            />
          ))}
        </div>
      )}
    </>
  );
}

function DownloadProgress({
  download,
  place,
}: Readonly<{
  download: SceneDownload;
  /** Such as "1 of 2", and null for the only one. */
  place: string | null;
}>) {
  const stage = DOWNLOAD_STAGE[download.stage];
  const name = place === null ? stage : `${stage}, ${place}`;
  return (
    <div className="space-y-2">
      <div className="flex items-center justify-between gap-3 text-sm text-foreground">
        <span>{stage}</span>
        {download.percent !== null && <span>{`${String(download.percent)}%`}</span>}
      </div>
      {download.percent !== null && <ProgressBar percent={download.percent} label={name} />}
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
      [FACT_TYPE, view.itemType === "movie" ? TYPE_MOVIE : null],
      [SCENE_FACT_QUALITY, view.qualityName],
      [SCENE_FACT_FINGERPRINT, view.fileFitsScene === false ? SCENE_FINGERPRINT_DIFFERS : null],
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
          <FactValue {...fact} view={view} profileChange={profileChange} />
        </div>
      ))}
    </dl>
  );
}

function FactValue({
  label,
  named,
  view,
  profileChange,
}: Readonly<{
  label: string;
  named: string;
  view: SceneDetailView;
  profileChange: ProfileChange | null;
}>) {
  const light = useLightScheme();
  if (label === QUALITY_PROFILE && profileChange !== null) {
    return (
      <dd className="flex min-w-0 flex-1 justify-end">
        <ProfileControl name={named} view={view} {...profileChange} />
      </dd>
    );
  }
  if (label === SCENE_FACT_FINGERPRINT) {
    return (
      <dd className="flex min-w-0 flex-1 items-center justify-end gap-1.5 text-foreground">
        <TriangleAlert
          className="h-3.5 w-3.5 shrink-0"
          style={{ color: hueColor("amber", light) }}
          aria-hidden="true"
        />
        {named}
      </dd>
    );
  }
  if (label === FACT_TYPE) {
    return (
      <dd className="flex min-w-0 flex-1 items-center justify-end gap-1.5 text-foreground">
        <Film className="h-3.5 w-3.5 shrink-0 text-secondary" aria-hidden="true" />
        {named}
      </dd>
    );
  }
  // A name from Whisparr has no length bound.
  return (
    <dd className="min-w-0 flex-1 truncate text-right text-foreground" title={named}>
      {named}
    </dd>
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
        className="inline-flex min-w-0 items-center gap-1 rounded pl-1 text-foreground hover:text-accent focus:outline-none focus:ring-2 focus:ring-accent aria-disabled:opacity-60"
        style={reach(12)}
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
