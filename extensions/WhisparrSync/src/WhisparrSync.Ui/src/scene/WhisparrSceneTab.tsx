/**
 * The scene tab of the video page. No outer padding and no width limit, because Cove pads the tab
 * panel already.
 */
import { useEffect, useRef, useState, type RefObject } from "react";

import type { SceneDetailView } from "../wire";
import { describeRefusal } from "../common/lib/refusal";
import { connectionSentence } from "../common/lib/setupState";
import { useAccess } from "../common/lib/useAccess";
import { useSetup } from "../common/lib/useSetup";
import { AsyncRegion } from "../common/ui/AsyncRegion";
import { deriveAsyncRegionState } from "../common/ui/asyncRead";
import { CoveLinksContext } from "../common/ui/PlaceSentence";
import { ReleasesDialog, UNKNOWN_SCENE } from "../common/ui/ReleasesDialog";
import { NotLinkedChip, StateChip } from "../common/ui/StateChip";
import {
  NOT_LINKED_MARKER,
  STATE_VOCABULARY,
  type StateDescription,
} from "../common/ui/stateVocabulary";
import { WhisparrHeading } from "../common/ui/WhisparrHeading";
import {
  READ_IS_STALE,
  sourceName,
  STATUS_NEEDS_VIDEOS_VIEW,
  statusNotRead,
  WHISPARR_LOGO_NAME,
} from "../common/ui/copy";
import { sceneMark, type SceneMark } from "./sceneControls";
import { useSceneDetail, type SceneDetail } from "./useSceneDetail";
import { SceneProblem } from "./SceneProblem";
import { ReadMovie } from "./ReadMovie";
import { ReadScene } from "./ReadScene";

export function WhisparrSceneTab({ entityId }: Readonly<{ entityId: number }>) {
  const focused = useRef<Element | null>(null);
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
      {/* Cove keeps this tab when the user goes to another video, and a press is about one. */}
      <Scene key={entityId} coveId={entityId} focused={focused} />
    </div>
  );
}

function Scene({
  coveId,
  focused,
}: Readonly<{
  coveId: number;
  /** The element in the tab that has focus, or had it when a press or another video removed it. */
  focused: RefObject<Element | null>;
}>) {
  const scene = useSceneDetail(coveId);
  const { canChange, canOpenSettings, canResume } = useAccess();
  const heading = useRef<HTMLFieldSetElement>(null);

  // The browser drops focus to the top of the page when the focused button goes away. Another
  // video's button is never the focused one, even where it has the same name: Cove's queue moves on
  // by itself, and a key press would act on it.
  useEffect(() => {
    if (focused.current?.isConnected !== false || document.activeElement !== document.body) return;
    heading.current?.focus();
  });

  const region = deriveAsyncRegionState(scene.read);
  const view = scene.view;
  const mark = sceneMark(view, region.status === "reading");

  return (
    <CoveLinksContext value={canOpenSettings}>
      <fieldset
        ref={heading}
        aria-label={
          mark === null ? WHISPARR_LOGO_NAME : `${WHISPARR_LOGO_NAME}, ${describeMark(mark).label}`
        }
        tabIndex={-1}
        className="flex min-w-0 items-center justify-between focus:outline-none"
      >
        <h3 className="flex">
          <WhisparrHeading className="text-sm font-semibold uppercase tracking-wide text-muted" />
        </h3>
        {mark !== null && <MarkChip mark={mark} />}
      </fieldset>
      <AsyncRegion
        state={region}
        content={
          view === null ? null : (
            <SceneSurface
              coveId={coveId}
              scene={scene}
              heading={heading}
              view={view}
              stale={region.outage}
              canChange={canChange}
              canResume={canResume}
            />
          )
        }
        failed={
          <SceneProblem
            reason={scene.readRefused ? STATUS_NEEDS_VIDEOS_VIEW : statusNotRead("scene")}
            onTryAgain={scene.readRefused ? null : scene.readAgain}
          />
        }
      />
    </CoveLinksContext>
  );
}

function describeMark(mark: SceneMark): StateDescription {
  return mark === "notLinked" ? NOT_LINKED_MARKER : STATE_VOCABULARY[mark];
}

function MarkChip({ mark }: Readonly<{ mark: SceneMark }>) {
  return mark === "notLinked" ? <NotLinkedChip /> : <StateChip state={mark} />;
}

function SceneSurface({
  coveId,
  scene,
  heading,
  view,
  stale,
  canChange,
  canResume,
}: Readonly<{
  coveId: number;
  scene: SceneDetail;
  heading: RefObject<HTMLElement | null>;
  view: SceneDetailView;
  /** The last read failed, so these are the values the read before it answered. */
  stale: boolean;
  canChange: boolean;
  /** Whether the account can resume paused downloads. */
  canResume: boolean;
}>) {
  const setup = useSetup().state;
  const [choosesRelease, setChoosesRelease] = useState(false);
  const fromSetup =
    view.refusal === "didNotReachWhisparr" || view.refusal === "notConfigured"
      ? connectionSentence(setup)
      : null;
  const refusal =
    fromSetup ??
    describeRefusal({ kind: view.refusal }, { kind: "scene", source: view.source }, "read");
  const staleReason = scene.readRefused
    ? `${READ_IS_STALE} ${STATUS_NEEDS_VIDEOS_VIEW}`
    : READ_IS_STALE;
  // The notice over older values already offers a new read.
  const tryAgain = stale ? null : scene.readAgain;

  return (
    <>
      {stale && (
        <SceneProblem
          reason={staleReason}
          onTryAgain={scene.readRefused ? null : scene.readAgain}
        />
      )}
      {refusal !== null && (
        <SceneProblem
          reason={refusal}
          // Every other refusal answers the same way when asked again.
          onTryAgain={
            view.refusal === "didNotReachWhisparr" && fromSetup === null ? tryAgain : null
          }
        />
      )}
      {view.itemType === "movie" && <ReadMovie view={view} />}
      {view.itemType === "scene" && refusal === null && (
        <ReadScene
          coveId={coveId}
          scene={scene}
          view={view}
          canChange={canChange}
          canResume={canResume}
          setup={setup}
          tryAgain={tryAgain}
          onChooseRelease={() => setChoosesRelease(true)}
        />
      )}
      {/* Here, so that it stays open when a later read of the scene fails. */}
      {choosesRelease && (
        <ReleasesDialog
          place={{ on: "tab", coveId }}
          onPage={UNKNOWN_SCENE}
          provider={sourceName(view.source)}
          canResume={canResume}
          onSent={scene.releaseWasSent}
          onSceneChanged={scene.readAgain}
          onClose={() => setChoosesRelease(false)}
          returnFocusTo={heading}
        />
      )}
    </>
  );
}
