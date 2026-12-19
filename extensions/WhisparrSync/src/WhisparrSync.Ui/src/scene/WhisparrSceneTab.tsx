/**
 * The scene tab, mounted on the video detail page.
 *
 * No outer padding and no max-width wrapper: the host already pads the tab panel. Every visual is
 * a host-emitted utility class, because an extension CSS bundle is page-global and would leak
 * onto every host page.
 */
import type { ReactNode } from "react";
import { ExternalLink } from "lucide-react";
import { Button, Spinner, StatusText } from "@cove-extensions/ui-shared";

import type { SceneDetailView } from "../wire";
import { useSetupReadiness } from "../common/lib/useSetupReadiness";
import { AsyncRegion } from "../common/ui/AsyncRegion";
import { deriveAsyncRegionState } from "../common/ui/asyncRegionLogic";
import { DisabledControl } from "../common/ui/DisabledControl";
import { RefusalNotice } from "../common/ui/RefusalNotice";
import { SettingsPathSentence } from "../common/ui/SettingsPathSentence";
import { StateChip } from "../common/ui/StateChip";
import { WhisparrLogo } from "../common/ui/WhisparrLogo";
import {
  downloadLine,
  MONITORING_COULD_NOT_BE_READ,
  OPEN_IN_WHISPARR,
  READ_IS_STALE,
  SCENE_FACT_CUTOFF,
  SCENE_FACT_DOWNLOAD,
  SCENE_FACT_PROFILE,
  SCENE_FACT_QUALITY,
  SCENE_HEADER_WHISPARR,
  SCENE_LINK_MY_FILE,
  SCENE_PROFILE_NOT_READ,
  TRY_AGAIN,
  WAITING_FOR_WHISPARR,
} from "../common/ui/copy";
import { deriveFileLink, deriveSceneControls, sceneReadRefusal } from "./sceneControlLogic";
import { useSceneDetail, type SceneDetail } from "./useSceneDetail";

export function WhisparrSceneTab({ entityId }: Readonly<{ entityId: number }>) {
  const scene = useSceneDetail(entityId);
  const setupReason = useSetupReadiness();
  const tryAgain = <TryAgain onClick={scene.retry} />;
  const couldNotBeRead = (
    <>
      <RefusalNotice reason={MONITORING_COULD_NOT_BE_READ} affectedControls={1} />
      {tryAgain}
    </>
  );

  return (
    <div className="space-y-4">
      <AsyncRegion
        state={deriveAsyncRegionState(scene.read)}
        outageNotice={
          <>
            <RefusalNotice reason={READ_IS_STALE} affectedControls={1} />
            {tryAgain}
          </>
        }
        content={
          scene.view === null ? null : (
            <SceneSurface
              scene={scene}
              view={scene.view}
              setupReason={setupReason}
              tryAgain={tryAgain}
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
  return (
    <div>
      <Button variant="ghost" onClick={onClick}>
        {TRY_AGAIN}
      </Button>
    </div>
  );
}

function SceneSurface({
  scene,
  view,
  setupReason,
  tryAgain,
}: Readonly<{
  scene: SceneDetail;
  view: SceneDetailView;
  setupReason: string | null;
  tryAgain: ReactNode;
}>) {
  const refusedRead = sceneReadRefusal(view.refusal, view.source);
  if (refusedRead.sentence !== null) {
    return (
      <>
        <RefusalNotice
          reason={refusedRead.sentence}
          affectedControls={refusedRead.affectedControls}
        />
        {view.refusal === "didNotReachWhisparr" ? tryAgain : null}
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
      <div className="flex items-center justify-between">
        <div className="flex items-center gap-2">
          {/* The logo declares the same accessible name as the word beside it, so the pair would
              otherwise announce twice. */}
          <span aria-hidden="true" className="flex">
            <WhisparrLogo className="h-4 w-4" />
          </span>
          <span className="text-xs font-semibold uppercase tracking-wide text-secondary">
            {SCENE_HEADER_WHISPARR}
          </span>
        </div>
        <StateChip state={panel.state} />
      </div>
      {view.profileReadDidNotComplete ? (
        <>
          <RefusalNotice reason={SCENE_PROFILE_NOT_READ} affectedControls={1} />
          {tryAgain}
        </>
      ) : null}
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
          <RefusalNotice reason={fileLink.warning} affectedControls={1} />
          <DisabledControl
            name={SCENE_LINK_MY_FILE}
            onClick={scene.linkFile}
            variant="ghost"
            fill
            reason={fileLink.reason}
          />
        </div>
      )}
      {fileLink.statusLine === null ? null : (
        <StatusText kind={fileLink.statusLine.failed ? "error" : "success"}>
          <SettingsPathSentence sentence={fileLink.statusLine.sentence} />
        </StatusText>
      )}
      {panel.sharedReason === null ? null : (
        <RefusalNotice reason={panel.sharedReason} affectedControls={panel.affectedControls} />
      )}
      {panel.state === "statusUnknown" ? tryAgain : null}
      <div className="space-y-2">
        <div className="rounded-lg border border-border">
          {panel.controls.map((control, index) => (
            <div
              key={control.key}
              className={index === 0 ? "px-3 py-2" : "border-t border-border px-3 py-2"}
            >
              <DisabledControl
                name={control.label}
                onClick={() => {
                  scene.act(control.verb);
                }}
                variant={control.reason === null ? control.variant : "ghost"}
                fill
                reason={control.reason}
              />
            </div>
          ))}
        </div>
        {acting ? (
          <span className="inline-flex items-center gap-2 text-xs text-secondary">
            <Spinner />
            {WAITING_FOR_WHISPARR}
          </span>
        ) : panel.statusLine === null ? null : (
          <StatusText kind={panel.statusLine.failed ? "error" : "success"}>
            <SettingsPathSentence sentence={panel.statusLine.sentence} />
          </StatusText>
        )}
      </div>
    </>
  );
}

function SceneFacts({ view }: Readonly<{ view: SceneDetailView }>) {
  const facts = (
    [
      [SCENE_FACT_QUALITY, view.qualityName],
      [SCENE_FACT_PROFILE, view.qualityProfileName],
      [SCENE_FACT_CUTOFF, view.cutoffName],
      [SCENE_FACT_DOWNLOAD, view.download == null ? null : downloadLine(view.download)],
    ] as const
  ).flatMap(([label, named]) => (named === null ? [] : [{ label, named }]));

  if (facts.length === 0) return null;

  return (
    <dl className="space-y-2 rounded-lg border border-border bg-card px-3 py-2">
      {facts.map((fact) => (
        <FactRow key={fact.label} label={fact.label} named={fact.named} />
      ))}
    </dl>
  );
}

function FactRow({ label, named }: Readonly<{ label: string; named: string }>) {
  return (
    <div className="flex items-center gap-3">
      <dt className="text-xs text-secondary">{label}</dt>
      {/* An instance-supplied name has no length bound, so it truncates and carries the whole of
          itself in the title. */}
      <dd className="min-w-0 flex-1 truncate text-right text-sm text-foreground" title={named}>
        {named}
      </dd>
    </div>
  );
}
