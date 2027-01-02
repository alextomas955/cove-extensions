import { useState, type ReactNode } from "react";
import { ExternalLink } from "lucide-react";
import { Spinner } from "@cove-extensions/ui-shared";

import type { SceneDetailView } from "../wire";
import { removalLine } from "../common/lib/removalLine";
import type { SetupState } from "../common/lib/setupState";
import { useReleaseSearchStage } from "../common/lib/useReleases";
import { DisabledControl } from "../common/ui/DisabledControl";
import { Notice } from "../common/ui/Notice";
import { OutcomeLine, type Outcome } from "../common/ui/OutcomeLine";
import { PortaledConfirm } from "../common/ui/PortaledConfirm";
import {
  CHOOSE_A_RELEASE,
  CHOOSE_PICKS_THE_DOWNLOAD,
  chooseReleaseSuffix,
} from "../common/ui/releasesCopy";
import { REMOVAL_QUESTION, REMOVE_DOWNLOAD } from "../common/ui/removeDownloadCopy";
import {
  CHANGE_NEEDS_USE_PERMISSION,
  OPEN_IN_WHISPARR,
  statusNotRead,
  VERB_LABEL,
  WAITING_FOR_WHISPARR,
} from "../common/ui/copy";
import { SCENE_LINK_MY_FILE, SCENE_PROFILE_NOT_READ } from "./sceneCopy";
import { actionLine, fileLinkLine, linkUnderWay } from "./scenePress";
import {
  fileNotice,
  isHeld,
  lastDownloadNotice,
  sceneControls,
  type SceneControls,
} from "./sceneControls";
import type { SceneDetail } from "./useSceneDetail";
import { SceneProblem } from "./SceneProblem";
import { Downloads, SceneFacts } from "./SceneDetails";

const QUIET_BUTTON_CLASS =
  "min-h-11 items-center rounded py-1 text-sm font-medium text-secondary hover:text-foreground focus:outline-none focus:ring-2 focus:ring-accent aria-disabled:opacity-60 sm:min-h-0";

export function ReadScene({
  coveId,
  scene,
  view,
  canChange,
  canResume,
  setup,
  tryAgain,
  onChooseRelease,
}: Readonly<{
  coveId: number;
  scene: SceneDetail;
  view: SceneDetailView;
  canChange: boolean;
  /** Whether the account can resume paused downloads. */
  canResume: boolean;
  setup: SetupState;
  tryAgain: (() => void) | null;
  onChooseRelease: () => void;
}>) {
  const offered = sceneControls(view);
  const { control } = offered;
  const [asksToRemove, setAsksToRemove] = useState(false);
  const releaseSearch = useReleaseSearchStage({ on: "tab", coveId });
  const underWay = linkUnderWay(scene.linkRun);
  const unread = partNotRead(view);
  const file = canChange ? fileNotice(view, underWay) : null;
  const acting = [scene.press, scene.linkPress, scene.removal].some(
    ({ kind }) => kind === "inFlight",
  );
  const checkingSetup = setup.kind === "checking";
  const blocked = setup.sentence ?? (acting ? WAITING_FOR_WHISPARR : null);

  const line = lineOf(scene, view, canResume);
  const searching =
    scene.latest === "action" &&
    scene.press.kind === "answered" &&
    scene.press.sent === "search" &&
    scene.press.answer.refusal.kind === "none";

  // Not drawn for controls that cannot be pressed.
  const captions = setup.kind === "ready" ? captionsFor(offered, searching) : [];

  return (
    <>
      {offered.explanation !== null && (
        <p className="text-sm text-secondary">{offered.explanation}</p>
      )}
      {unread !== null && <SceneProblem reason={unread} onTryAgain={tryAgain} />}
      {canChange && setup.sentence !== null && !checkingSetup && (
        <SceneProblem reason={setup.sentence} />
      )}
      {file !== null && (
        <Notice tone={file.tone} text={file.text}>
          <DisabledControl
            name={underWay?.controlName ?? SCENE_LINK_MY_FILE}
            onClick={scene.linkFile}
            fill
            busy={underWay !== null}
            reason={blocked ?? underWay?.reason ?? null}
          />
        </Notice>
      )}
      {/* Whisparr keeps downloading a scene that goes on its exclusion list, so no state hides this. */}
      <Downloads downloads={view.downloads} />
      {view.lastDownloadFailure !== null && (
        <Notice tone="problem" text={lastDownloadNotice(view.lastDownloadFailure)} />
      )}
      {isHeld(view.state) && (
        <SceneFacts
          view={view}
          profileChange={
            canChange && setup.kind === "ready"
              ? { reason: blocked, onChoose: (profile) => scene.act({ profile }) }
              : null
          }
        />
      )}
      {canChange && control !== null && (
        <div className="space-y-2">
          <div className="flex gap-2">
            <DisabledControl
              // Monitor and Unmonitor are one control, so it keeps focus through the press.
              key={control.verb === "unmonitor" ? "monitor" : control.verb}
              name={control.label}
              onClick={() => scene.act(control.verb)}
              variant={control.variant}
              fill
              className="whitespace-nowrap"
              reason={blocked}
            />
            {offered.offersRemoval && (
              <DisabledControl
                name={REMOVE_DOWNLOAD}
                onClick={() => setAsksToRemove(true)}
                variant="ghost"
                fill
                className="whitespace-nowrap"
                reason={blocked}
              />
            )}
          </div>
          {offered.offersSearch && (
            <div className="flex gap-2">
              <DisabledControl
                name={VERB_LABEL.search}
                onClick={() => scene.act("search")}
                variant="ghost"
                fill
                reason={blocked}
              />
              <DisabledControl
                name={CHOOSE_A_RELEASE}
                nameSuffix={
                  releaseSearch === null ? undefined : chooseReleaseSuffix(null, releaseSearch)
                }
                onClick={onChooseRelease}
                variant="ghost"
                fill
                className="whitespace-nowrap"
                busy={releaseSearch !== null}
                reason={blocked}
              />
            </div>
          )}
          {captions.length !== 0 && <p className="text-xs text-secondary">{captions.join(" ")}</p>}
        </div>
      )}
      {!canChange && <p className="text-sm text-secondary">{CHANGE_NEEDS_USE_PERMISSION}</p>}
      <div>
        <p role="status" aria-live="polite">
          {canChange && (checkingSetup || acting) ? (
            <span className="inline-flex items-center gap-2 text-sm text-secondary">
              <Spinner />
              {checkingSetup ? setup.sentence : WAITING_FOR_WHISPARR}
            </span>
          ) : (
            // The notice shows this sentence, and is not a live region.
            underWay !== null && <span className="sr-only">{underWay.sentence}</span>
          )}
        </p>
        <OutcomeLine outcome={line} size="sm" />
      </div>
      <SceneFooter
        whisparrUrl={view.whisparrUrl}
        exclude={
          canChange && offered.offersExclude ? (
            <div className="ml-auto flex min-w-0 items-center gap-2">
              {setup.kind === "ready" && offered.excludeCaption !== null && (
                <p className="text-right text-xs text-secondary">{offered.excludeCaption}</p>
              )}
              <DisabledControl
                name={VERB_LABEL.exclude}
                onClick={() => scene.act("exclude")}
                variant="plain"
                className={QUIET_BUTTON_CLASS}
                reason={blocked}
              />
            </div>
          ) : null
        }
      />
      {asksToRemove && (
        <PortaledConfirm
          label={REMOVE_DOWNLOAD}
          message={REMOVAL_QUESTION}
          destructive
          onConfirm={() => {
            setAsksToRemove(false);
            scene.removeDownloads();
          }}
          onCancel={() => setAsksToRemove(false)}
        />
      )}
    </>
  );
}

function lineOf(scene: SceneDetail, view: SceneDetailView, canResume: boolean): Outcome | null {
  switch (scene.latest) {
    case "action":
      return actionLine(scene.press, view, canResume);
    case "linkFile":
      return fileLinkLine(scene.linkPress, scene.linkRun, view.source);
    case "removal":
      // For any other refusal the setup and the account are read again, and that reading says why.
      if (scene.removal.kind === "refused" && scene.removal.by !== "filesDeletePermission") {
        return null;
      }
      // After a failed read the view is from before the removal.
      return removalLine(scene.removal, scene.read.failed ? null : view);
  }
}

export function SceneFooter({
  whisparrUrl,
  exclude,
}: Readonly<{ whisparrUrl: string | null; exclude: ReactNode }>) {
  if (whisparrUrl === null && exclude === null) return null;
  return (
    <div className="flex flex-wrap items-center justify-between gap-x-3 border-t border-border pt-3 sm:flex-nowrap">
      {whisparrUrl === null ? (
        <span />
      ) : (
        <a
          href={whisparrUrl}
          target="_blank"
          rel="noreferrer"
          className="inline-flex min-h-11 shrink-0 items-center gap-1 text-sm text-accent hover:underline sm:min-h-0"
        >
          <ExternalLink className="h-3.5 w-3.5" aria-hidden="true" />
          {OPEN_IN_WHISPARR}
        </a>
      )}
      {exclude}
    </div>
  );
}

// Search can download the scene, which the line of a search that runs says already.
function captionsFor(offered: SceneControls, searching: boolean): string[] {
  return [
    searching ? null : offered.caption,
    offered.offersSearch ? CHOOSE_PICKS_THE_DOWNLOAD : null,
  ].filter((sentence) => sentence !== null);
}

function partNotRead(view: SceneDetailView): string | null {
  if (view.state === "statusUnknown") return statusNotRead("scene");
  return view.profileReadDidNotComplete ? SCENE_PROFILE_NOT_READ : null;
}
