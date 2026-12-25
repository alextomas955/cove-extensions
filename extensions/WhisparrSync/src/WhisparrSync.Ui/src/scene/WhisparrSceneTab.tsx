/**
 * The scene tab, mounted on the video detail page.
 *
 * No outer padding and no max-width wrapper: the host already pads the tab panel. Every visual is
 * a host-emitted utility class, because an extension CSS bundle is page-global and would leak
 * onto every host page.
 */
import { useEffect, useRef, type ReactNode } from "react";
import { ExternalLink } from "lucide-react";
import { ProgressBar, Spinner } from "@cove-extensions/ui-shared";

import type { SceneDetailView, SceneDownload } from "../wire";
import {
  useCanChangeWhisparr,
  useCanOpenSettings,
  useSetupReadiness,
} from "../common/lib/useSetupReadiness";
import { AsyncRegion } from "../common/ui/AsyncRegion";
import { deriveAsyncRegionState } from "../common/ui/asyncRegionLogic";
import { DisabledControl } from "../common/ui/DisabledControl";
import { Notice, noticeTextOf } from "../common/ui/Notice";
import { OFF_SCREEN } from "../common/ui/offScreen";
import { MarkedOutcomeLine } from "../common/ui/OutcomeLine";
import { NotLinkedChip, StateChip } from "../common/ui/StateChip";
import {
  NOT_LINKED_MARKER,
  STATE_VOCABULARY,
  type StateDescription,
} from "../common/ui/stateVocabularyLogic";
import { WhisparrHeading } from "../common/ui/WhisparrHeading";
import {
  CHANGE_NEEDS_CONFIGURE_PERMISSION,
  downloadStage,
  KEY_REFUSED_ELSEWHERE,
  OPEN_IN_WHISPARR,
  READ_IS_STALE,
  SCENE_FACT_PROFILE,
  SCENE_FACT_QUALITY,
  SCENE_FACT_UPGRADES,
  SCENE_LINK_MY_FILE,
  SCENE_LINK_RUNNING,
  SCENE_LINKING,
  SCENE_PROFILE_NOT_READ,
  SETUP_IS_BEING_CHECKED,
  STATUS_NEEDS_VIDEOS_VIEW,
  statusNotRead,
  TRY_AGAIN,
  VERB_LABEL,
  WAITING_FOR_WHISPARR,
  WHISPARR_LOGO_NAME,
} from "../common/ui/copy";
import {
  actionLine,
  downloadNotice,
  fileLinkLine,
  fileNotice,
  isHeld,
  sceneControls,
  sceneMark,
  sceneReadRefusal,
  type SceneControls,
  type SceneMark,
  type SceneStatusLine,
} from "./sceneControlLogic";
import { useSceneDetail, type SceneDetail } from "./useSceneDetail";

const QUIET_BUTTON_CLASS =
  "rounded py-1 text-sm font-medium text-secondary hover:text-foreground focus:outline-none focus:ring-2 focus:ring-accent aria-disabled:opacity-60";

export function WhisparrSceneTab({ entityId }: Readonly<{ entityId: number }>) {
  // Cove keeps this tab across a navigation between two video pages. Without the key, the answer to
  // a press on the first one would show on the second.
  return <SceneTab key={entityId} coveId={entityId} />;
}

function SceneTab({ coveId }: Readonly<{ coveId: number }>) {
  const scene = useSceneDetail(coveId);
  const coveLinks = useCanOpenSettings();
  const canChange = useCanChangeWhisparr();
  const heading = useRef<HTMLDivElement>(null);
  const focused = useRef<Element | null>(null);

  // A press can take away the button that was pressed, and the browser then drops focus to the top
  // of the page. Focus goes to the heading, which names the new state.
  useEffect(() => {
    if (focused.current?.isConnected !== false || document.activeElement !== document.body) return;
    focused.current = null;
    heading.current?.focus();
  });

  const region = deriveAsyncRegionState(scene.read);
  const view = scene.view;
  const mark = sceneMark(view, region.status === "reading");
  const couldNotBeRead = (
    <Problem
      reason={scene.readRefused ? STATUS_NEEDS_VIDEOS_VIEW : statusNotRead("scene")}
      coveLinks={coveLinks}
      onTryAgain={scene.readRefused ? null : scene.retry}
    />
  );

  return (
    <div
      className="space-y-4"
      onFocus={(event) => {
        focused.current = event.target;
      }}
      onBlur={(event) => {
        // The element stays active when only the window loses focus.
        if (document.activeElement !== event.target) focused.current = null;
      }}
    >
      <div
        ref={heading}
        role="group"
        aria-label={
          mark === null ? WHISPARR_LOGO_NAME : `${WHISPARR_LOGO_NAME}, ${describeMark(mark).label}`
        }
        tabIndex={-1}
        className="flex items-center justify-between focus:outline-none"
      >
        <h3>
          <WhisparrHeading className="text-sm font-semibold uppercase tracking-wide text-muted" />
        </h3>
        {mark !== null && <MarkChip mark={mark} />}
      </div>
      <AsyncRegion
        state={region}
        content={
          view === null ? null : (
            <SceneSurface
              scene={scene}
              view={view}
              stale={region.outage}
              coveLinks={coveLinks}
              canChange={canChange}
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

function describeMark(mark: SceneMark): StateDescription {
  return mark === "notLinked" ? NOT_LINKED_MARKER : STATE_VOCABULARY[mark];
}

function MarkChip({ mark }: Readonly<{ mark: SceneMark }>) {
  return mark === "notLinked" ? <NotLinkedChip /> : <StateChip state={mark} />;
}

function Problem({
  reason,
  coveLinks,
  onTryAgain = null,
}: Readonly<{
  reason: string;
  coveLinks: boolean;
  /** Null where a new read would answer the same. */
  onTryAgain?: (() => void) | null;
}>) {
  return (
    <Notice tone="problem" text={noticeTextOf(reason)} coveLinks={coveLinks}>
      {onTryAgain !== null && (
        <DisabledControl name={TRY_AGAIN} reason={null} onClick={onTryAgain} variant="ghost" fill />
      )}
    </Notice>
  );
}

function SceneSurface({
  scene,
  view,
  stale,
  coveLinks,
  canChange,
}: Readonly<{
  scene: SceneDetail;
  view: SceneDetailView;
  /** The last read failed, so these are the values the read before it answered. */
  stale: boolean;
  /** False for an account Cove shows no settings page to. */
  coveLinks: boolean;
  /** False for an account that cannot change Whisparr. */
  canChange: boolean;
}>) {
  const setupReason = useSetupReadiness();
  // The scene read gives one answer for a Whisparr that is not running and one that refuses the API
  // key. Only the setup says that the key is why.
  const keyRefused =
    view.refusal === "didNotReachWhisparr" && setupReason === KEY_REFUSED_ELSEWHERE;
  const refusal = keyRefused ? setupReason : sceneReadRefusal(view.refusal, view.source);
  // Reading again needs the same permission the refused read needed.
  const staleReason = scene.readRefused
    ? `${READ_IS_STALE} ${STATUS_NEEDS_VIDEOS_VIEW}`
    : READ_IS_STALE;
  // The notice over older values already offers a new read.
  const tryAgain = stale ? null : scene.retry;

  return (
    <>
      {stale && (
        <Problem
          reason={staleReason}
          coveLinks={coveLinks}
          onTryAgain={scene.readRefused ? null : scene.retry}
        />
      )}
      {refusal === null ? (
        <ReadScene
          scene={scene}
          view={view}
          coveLinks={coveLinks}
          canChange={canChange}
          setupReason={setupReason}
          tryAgain={tryAgain}
        />
      ) : (
        <Problem
          reason={refusal}
          coveLinks={coveLinks}
          // Every other refusal answers the same way when asked again.
          onTryAgain={view.refusal === "didNotReachWhisparr" && !keyRefused ? tryAgain : null}
        />
      )}
    </>
  );
}

function ReadScene({
  scene,
  view,
  coveLinks,
  canChange,
  setupReason,
  tryAgain,
}: Readonly<{
  scene: SceneDetail;
  view: SceneDetailView;
  coveLinks: boolean;
  canChange: boolean;
  setupReason: string | null;
  tryAgain: (() => void) | null;
}>) {
  const offered = sceneControls(view);
  const linkRunning = scene.linkRun?.state === "running";
  const unread = partNotRead(view);
  const file = canChange ? fileNotice(view, linkRunning) : null;
  const acting = scene.acting || scene.linking;
  const checkingSetup = setupReason === SETUP_IS_BEING_CHECKED;
  const blocked = setupReason ?? (acting ? WAITING_FOR_WHISPARR : null);

  const verbLine =
    acting || !scene.verbIsLatest
      ? null
      : actionLine({
          verb: scene.actionVerb,
          state: view.state,
          failed: scene.actionFailed,
          refusal: scene.actionRefusal,
          source: view.source,
          searchIsWithWhisparr: scene.searchIsWithWhisparr,
        });
  const line = scene.verbIsLatest
    ? verbLine
    : fileLinkLine({
        failed: scene.linkFailed,
        refusal: scene.linkRefusal,
        source: view.source,
        run: scene.linkRun,
      });

  // Not drawn for controls that cannot be pressed.
  const captions = setupReason === null ? captionsFor(offered, verbLine) : [];

  return (
    <>
      {offered.explanation !== null && (
        <p className="text-sm text-secondary">{offered.explanation}</p>
      )}
      {unread !== null && <Problem reason={unread} coveLinks={coveLinks} onTryAgain={tryAgain} />}
      {canChange && setupReason !== null && !checkingSetup && (
        <Problem reason={setupReason} coveLinks={coveLinks} />
      )}
      {file !== null && (
        <Notice tone={file.tone} text={file.text} coveLinks={coveLinks}>
          <DisabledControl
            name={linkRunning ? SCENE_LINKING : SCENE_LINK_MY_FILE}
            onClick={scene.linkFile}
            fill
            busy={linkRunning}
            reason={blocked ?? (linkRunning ? WAITING_FOR_WHISPARR : null)}
          />
        </Notice>
      )}
      {/* Whisparr keeps downloading a scene that goes on its exclusion list, so no state hides this. */}
      {view.download != null && <Download download={view.download} coveLinks={coveLinks} />}
      {isHeld(view.state) && <SceneFacts view={view} />}
      {canChange && offered.controls.length > 0 && (
        <div className="space-y-2">
          <div className="flex gap-2">
            {offered.controls.map((control) => (
              <DisabledControl
                // One control that changes its name, so it keeps focus through the press.
                key={control.verb === "unmonitor" ? "monitor" : control.verb}
                name={control.label}
                onClick={() => {
                  scene.act(control.verb);
                }}
                variant={control.variant}
                fill
                reason={blocked}
              />
            ))}
          </div>
          {captions.length !== 0 && <p className="text-xs text-secondary">{captions.join(" ")}</p>}
        </div>
      )}
      {!canChange && <p className="text-sm text-secondary">{CHANGE_NEEDS_CONFIGURE_PERMISSION}</p>}
      <div>
        <p role="status" aria-live="polite">
          {canChange && (checkingSetup || acting) ? (
            <span className="inline-flex items-center gap-2 text-sm text-secondary">
              <Spinner />
              {checkingSetup ? SETUP_IS_BEING_CHECKED : WAITING_FOR_WHISPARR}
            </span>
          ) : (
            // The notice shows this sentence, and is not a live region.
            linkRunning && <span style={OFF_SCREEN}>{SCENE_LINK_RUNNING}</span>
          )}
        </p>
        <MarkedOutcomeLine
          failed={line?.failed ?? false}
          sentence={line?.sentence ?? null}
          coveLinks={coveLinks}
        />
      </div>
      <SceneFooter
        whisparrUrl={view.whisparrUrl ?? null}
        exclude={
          canChange && offered.offersExclude ? (
            <DisabledControl
              name={VERB_LABEL.exclude}
              onClick={() => {
                scene.act("exclude");
              }}
              variant="plain"
              className={QUIET_BUTTON_CLASS}
              reason={blocked}
            />
          ) : null
        }
      />
    </>
  );
}

function SceneFooter({
  whisparrUrl,
  exclude,
}: Readonly<{ whisparrUrl: string | null; exclude: ReactNode }>) {
  if (whisparrUrl === null && exclude === null) return null;
  return (
    <div className="flex items-center justify-between gap-3 border-t border-border pt-3">
      {whisparrUrl === null ? (
        <span />
      ) : (
        <a
          href={whisparrUrl}
          target="_blank"
          rel="noreferrer"
          className="inline-flex items-center gap-1 text-sm text-accent hover:underline"
        >
          <ExternalLink className="h-3.5 w-3.5" aria-hidden="true" />
          {OPEN_IN_WHISPARR}
        </a>
      )}
      {exclude}
    </div>
  );
}

// What a search can download is not drawn over the line that says a search started.
function captionsFor(offered: SceneControls, verbLine: SceneStatusLine | null): string[] {
  const download = verbLine === null || verbLine.failed ? offered.caption : null;
  return [download, offered.excludeCaption].filter((sentence) => sentence !== null);
}

/** The part of Whisparr's answer that did not arrive, or null where all of it did. */
function partNotRead(view: SceneDetailView): string | null {
  if (view.state === "statusUnknown") return statusNotRead("scene");
  return view.profileReadDidNotComplete ? SCENE_PROFILE_NOT_READ : null;
}

function Download({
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
  const stage = downloadStage(download.stage);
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

function SceneFacts({ view }: Readonly<{ view: SceneDetailView }>) {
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
