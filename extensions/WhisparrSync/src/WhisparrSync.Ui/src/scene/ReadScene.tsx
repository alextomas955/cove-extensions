/** The scene tab for a scene whose read answered: its notices, its controls and its lines. */
import type { ReactNode } from "react";
import { ExternalLink } from "lucide-react";
import { Spinner } from "@cove-extensions/ui-shared";

import type { SceneDetailView } from "../wire";
import type { SetupState } from "../common/lib/setupLogic";
import { DisabledControl } from "../common/ui/DisabledControl";
import { Notice } from "../common/ui/Notice";
import { MarkedOutcomeLine, type Outcome } from "../common/ui/OutcomeLine";
import {
  CHANGE_NEEDS_CONFIGURE_PERMISSION,
  OPEN_IN_WHISPARR,
  statusNotRead,
  VERB_LABEL,
  WAITING_FOR_WHISPARR,
} from "../common/ui/copy";
import { SCENE_LINK_MY_FILE, SCENE_PROFILE_NOT_READ } from "./sceneCopy";
import { actionLine, fileLinkLine, linkUnderWay } from "./scenePressLogic";
import { fileNotice, isHeld, sceneControls, type SceneControls } from "./sceneControlLogic";
import type { SceneDetail } from "./useSceneDetail";
import { SceneProblem } from "./SceneProblem";
import { Download, SceneFacts } from "./SceneDetails";

const QUIET_BUTTON_CLASS =
  "rounded py-1 text-sm font-medium text-secondary hover:text-foreground focus:outline-none focus:ring-2 focus:ring-accent aria-disabled:opacity-60";

export function ReadScene({
  scene,
  view,
  coveLinks,
  canChange,
  setup,
  tryAgain,
}: Readonly<{
  scene: SceneDetail;
  view: SceneDetailView;
  coveLinks: boolean;
  canChange: boolean;
  setup: SetupState;
  tryAgain: (() => void) | null;
}>) {
  const offered = sceneControls(view);
  const underWay = linkUnderWay(scene.linkRun);
  const unread = partNotRead(view);
  const file = canChange ? fileNotice(view, underWay) : null;
  const acting = scene.press.kind === "inFlight" || scene.linkPress.kind === "inFlight";
  const checkingSetup = setup.kind === "checking";
  const blocked = setup.sentence ?? (acting ? WAITING_FOR_WHISPARR : null);

  const verbLine = scene.verbIsLatest ? actionLine(scene.press, view) : null;
  const line = scene.verbIsLatest
    ? verbLine
    : fileLinkLine(scene.linkPress, scene.linkRun, view.source);

  // Not drawn for controls that cannot be pressed.
  const captions = setup.kind === "ready" ? captionsFor(offered, verbLine) : [];

  return (
    <>
      {offered.explanation !== null && (
        <p className="text-sm text-secondary">{offered.explanation}</p>
      )}
      {unread !== null && (
        <SceneProblem reason={unread} coveLinks={coveLinks} onTryAgain={tryAgain} />
      )}
      {canChange && setup.sentence !== null && !checkingSetup && (
        <SceneProblem reason={setup.sentence} coveLinks={coveLinks} />
      )}
      {file !== null && (
        <Notice tone={file.tone} text={file.text} coveLinks={coveLinks}>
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
              {checkingSetup ? setup.sentence : WAITING_FOR_WHISPARR}
            </span>
          ) : (
            // The notice shows this sentence, and is not a live region.
            underWay !== null && <span className="sr-only">{underWay.sentence}</span>
          )}
        </p>
        <MarkedOutcomeLine outcome={line} coveLinks={coveLinks} />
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
function captionsFor(offered: SceneControls, verbLine: Outcome | null): string[] {
  const download = verbLine === null || verbLine.mark === "problem" ? offered.caption : null;
  return [download, offered.excludeCaption].filter((sentence) => sentence !== null);
}

/** The part of Whisparr's answer that did not arrive, or null where all of it did. */
function partNotRead(view: SceneDetailView): string | null {
  if (view.state === "statusUnknown") return statusNotRead("scene");
  return view.profileReadDidNotComplete ? SCENE_PROFILE_NOT_READ : null;
}
