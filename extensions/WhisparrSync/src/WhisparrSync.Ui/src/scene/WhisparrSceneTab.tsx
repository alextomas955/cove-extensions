/**
 * The scene tab, mounted on the video detail page.
 *
 * No outer padding and no max-width wrapper: the host already pads the tab panel. Every visual is
 * a host-emitted utility class, because an extension CSS bundle is page-global and would leak
 * onto every host page.
 */
import { ExternalLink } from "lucide-react";
import { LABEL_CLASS, Spinner } from "@cove-extensions/ui-shared";

import type { SceneDetailView, WhisparrEntityState } from "../wire";
import { useCanOpenSettings, useChangeReadiness } from "../common/lib/useSetupReadiness";
import { AsyncRegion } from "../common/ui/AsyncRegion";
import { deriveAsyncRegionState } from "../common/ui/asyncRegionLogic";
import { DisabledControl } from "../common/ui/DisabledControl";
import { OutcomeLine } from "../common/ui/OutcomeLine";
import { RefusalNotice } from "../common/ui/RefusalNotice";
import { StateChip } from "../common/ui/StateChip";
import { WhisparrHeading } from "../common/ui/WhisparrHeading";
import {
  downloadLine,
  OPEN_IN_WHISPARR,
  READ_IS_STALE,
  SCENE_FACT_CUTOFF,
  SCENE_FACT_DOWNLOAD,
  SCENE_FACT_FILE,
  SCENE_FACT_PROFILE,
  SCENE_FACT_QUALITY,
  SCENE_FILE_IN_WHISPARR,
  SCENE_FILE_NOT_IN_WHISPARR,
  SCENE_LINK_MY_FILE,
  SCENE_PROFILE_NOT_READ,
  STATUS_NEEDS_VIDEOS_VIEW,
  statusNotRead,
  TRY_AGAIN,
  WAITING_FOR_WHISPARR,
} from "../common/ui/copy";
import { deriveFileLink, deriveSceneControls, sceneReadRefusal } from "./sceneControlLogic";
import { useSceneDetail, type SceneDetail } from "./useSceneDetail";

export function WhisparrSceneTab({ entityId }: Readonly<{ entityId: number }>) {
  const scene = useSceneDetail(entityId);
  const setupReason = useChangeReadiness();
  const coveLinks = useCanOpenSettings();
  const region = deriveAsyncRegionState(scene.read);
  const view = scene.view;
  const chip: WhisparrEntityState | null =
    view?.state ?? (region.status === "reading" ? null : "statusUnknown");
  const couldNotBeRead = scene.readRefused ? (
    <RefusalNotice reason={STATUS_NEEDS_VIDEOS_VIEW} coveLinks={coveLinks} />
  ) : (
    <>
      <RefusalNotice reason={statusNotRead("scene")} coveLinks={coveLinks} />
      <TryAgain onClick={scene.retry} />
    </>
  );

  return (
    <div className="space-y-4">
      <div className="flex items-center justify-between">
        <h3>
          <WhisparrHeading className="text-sm font-semibold uppercase tracking-wide text-muted" />
        </h3>
        {chip === null ? null : <StateChip state={chip} />}
      </div>
      <AsyncRegion
        state={region}
        content={
          view === null ? null : (
            <SceneSurface
              scene={scene}
              view={view}
              stale={region.outage}
              setupReason={setupReason}
              coveLinks={coveLinks}
            />
          )
        }
        // Unreachable: every successful read carries a view and sets `hasContent`. It is given
        // the failed node so that reaching it states something.
        empty={couldNotBeRead}
        failed={couldNotBeRead}
      />
    </div>
  );
}

function TryAgain({ onClick }: Readonly<{ onClick: () => void }>) {
  return <DisabledControl name={TRY_AGAIN} reason={null} onClick={onClick} variant="ghost" fill />;
}

// Only an answer that came back incomplete can change when asked again. A refusal for any other
// reason answers the same way.
function answersAgain(view: SceneDetailView): boolean {
  if (view.refusal === "didNotReachWhisparr") return true;
  return (
    view.refusal === "none" && (view.profileReadDidNotComplete || view.state === "statusUnknown")
  );
}

function SceneSurface({
  scene,
  view,
  stale,
  setupReason,
  coveLinks,
}: Readonly<{
  scene: SceneDetail;
  view: SceneDetailView;
  /** The last read failed, so these are the values the read before it answered. */
  stale: boolean;
  setupReason: string | null;
  /** False for an account Cove shows no settings page to. */
  coveLinks: boolean;
}>) {
  // Reading again needs the same permission the refused read needed.
  const refused = stale && scene.readRefused;
  const tryAgain =
    !refused && (stale || answersAgain(view)) ? <TryAgain onClick={scene.retry} /> : null;
  const staleNotice = stale ? (
    <RefusalNotice
      reason={refused ? `${READ_IS_STALE} ${STATUS_NEEDS_VIDEOS_VIEW}` : READ_IS_STALE}
      coveLinks={coveLinks}
    />
  ) : null;

  const refusedRead = sceneReadRefusal(view.refusal, view.source);
  if (refusedRead.sentence !== null) {
    return (
      <>
        {staleNotice}
        <RefusalNotice
          reason={refusedRead.sentence}
          affectedControls={refusedRead.affectedControls}
          coveLinks={coveLinks}
        />
        {tryAgain}
      </>
    );
  }

  const acting = scene.acting || scene.linking;
  const panel = deriveSceneControls({
    view,
    acting,
    actionFailed: scene.actionFailed,
    actionRefusal: scene.actionRefusal,
    searchIsWithWhisparr: scene.searchIsWithWhisparr,
    setupReason,
  });
  const fileLink = deriveFileLink({
    view,
    acting,
    failed: scene.linkFailed,
    refusal: scene.linkRefusal,
    run: scene.linkRun,
    setupReason,
  });

  return (
    <>
      {staleNotice}
      {view.profileReadDidNotComplete ? (
        <RefusalNotice reason={SCENE_PROFILE_NOT_READ} coveLinks={coveLinks} />
      ) : null}
      {panel.sharedReason === null ? null : (
        <RefusalNotice
          reason={panel.sharedReason}
          affectedControls={panel.affectedControls}
          coveLinks={coveLinks}
        />
      )}
      {tryAgain}
      <SceneFacts view={view} />
      {view.whisparrUrl == null ? null : (
        <div>
          <a
            href={view.whisparrUrl}
            target="_blank"
            rel="noreferrer"
            className="inline-flex items-center gap-1 text-sm text-accent hover:underline"
          >
            <ExternalLink className="h-3.5 w-3.5" aria-hidden="true" />
            {OPEN_IN_WHISPARR}
          </a>
        </div>
      )}
      {fileLink.warning === null ? null : (
        <div className="space-y-2">
          <RefusalNotice reason={fileLink.warning} coveLinks={coveLinks} />
          <DisabledControl
            name={SCENE_LINK_MY_FILE}
            onClick={scene.linkFile}
            variant={fileLink.reason === null ? "primary" : "ghost"}
            fill
            reason={fileLink.reason}
          />
        </div>
      )}
      <div className="space-y-2">
        {panel.controls.map((control) => (
          <DisabledControl
            key={control.key}
            name={control.label}
            onClick={() => {
              scene.act(control.verb);
            }}
            variant={control.reason === null ? control.variant : "ghost"}
            fill
            reason={control.reason}
          />
        ))}
        {/* Last in the tab, so the always-mounted lines leave no gap while they are empty. */}
        <div>
          {acting ? (
            <span className="inline-flex items-center gap-2 text-xs text-secondary">
              <Spinner />
              {WAITING_FOR_WHISPARR}
            </span>
          ) : null}
          <OutcomeLine
            kind={fileLink.statusLine?.failed ? "error" : "success"}
            sentence={fileLink.statusLine?.sentence ?? null}
            coveLinks={coveLinks}
          />
          <OutcomeLine
            kind={panel.statusLine?.failed ? "error" : "success"}
            sentence={acting ? null : (panel.statusLine?.sentence ?? null)}
            coveLinks={coveLinks}
          />
        </div>
      </div>
    </>
  );
}

// Only a scene Whisparr has can have a file there. The read names the file's quality only when
// Whisparr has the file.
function fileFact(view: SceneDetailView): string | null {
  if (view.state !== "monitored" && view.state !== "unmonitored") return null;
  return view.coveFileNotInWhisparr || view.qualityName === null
    ? SCENE_FILE_NOT_IN_WHISPARR
    : SCENE_FILE_IN_WHISPARR;
}

function SceneFacts({ view }: Readonly<{ view: SceneDetailView }>) {
  const facts = (
    [
      [SCENE_FACT_FILE, fileFact(view)],
      [SCENE_FACT_QUALITY, view.qualityName],
      [SCENE_FACT_PROFILE, view.qualityProfileName],
      [SCENE_FACT_CUTOFF, view.cutoffName],
      [SCENE_FACT_DOWNLOAD, view.download == null ? null : downloadLine(view.download)],
    ] as const
  ).flatMap(([label, named]) => (named === null ? [] : [{ label, named }]));

  if (facts.length === 0) return null;

  return (
    <dl className="space-y-2">
      {facts.map((fact) => (
        <FactRow key={fact.label} label={fact.label} named={fact.named} />
      ))}
    </dl>
  );
}

function FactRow({ label, named }: Readonly<{ label: string; named: string }>) {
  return (
    <div className="flex items-center gap-3">
      <dt className={LABEL_CLASS}>{label}</dt>
      {/* An instance-supplied name has no length bound, so it truncates and carries the whole of
          itself in the title. */}
      <dd className="min-w-0 flex-1 truncate text-right text-sm text-foreground" title={named}>
        {named}
      </dd>
    </div>
  );
}
