/**
 * The scene tab, mounted on the video detail page.
 *
 * No outer padding and no max-width wrapper: the host already pads the tab panel. Every visual is
 * a host-emitted utility class, because an extension CSS bundle is page-global and would leak
 * onto every host page.
 */
import { useEffect, useRef, type RefObject } from "react";

import type { SceneDetailView } from "../wire";
import { keyRefusedSentence } from "../common/lib/setupLogic";
import { useAccess } from "../common/lib/useAccess";
import { useSetup } from "../common/lib/useSetup";
import { AsyncRegion } from "../common/ui/AsyncRegion";
import { deriveAsyncRegionState } from "../common/ui/asyncRegionLogic";
import { NotLinkedChip, StateChip } from "../common/ui/StateChip";
import {
  NOT_LINKED_MARKER,
  STATE_VOCABULARY,
  type StateDescription,
} from "../common/ui/stateVocabularyLogic";
import { WhisparrHeading } from "../common/ui/WhisparrHeading";
import {
  READ_IS_STALE,
  STATUS_NEEDS_VIDEOS_VIEW,
  statusNotRead,
  WHISPARR_LOGO_NAME,
} from "../common/ui/copy";
import { sceneMark, type SceneMark } from "./sceneControlLogic";
import { useSceneDetail, type SceneDetail } from "./useSceneDetail";
import { sceneReadRefusal } from "./sceneRefusalLogic";
import { SceneProblem } from "./SceneProblem";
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
      {/* Cove keeps this tab when the reader goes to another video, and a press is about one. */}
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
  const { canChange, canOpenSettings: coveLinks } = useAccess();
  const heading = useRef<HTMLFieldSetElement>(null);

  // The browser drops focus to the top of the page when the focused button goes away. Focus goes to
  // the heading, which names the new state. Another video's button is never the focused one, even
  // where it has the same name: Cove's queue moves on by itself, and a key press would act on it.
  useEffect(() => {
    if (focused.current?.isConnected !== false || document.activeElement !== document.body) return;
    heading.current?.focus();
  });

  const region = deriveAsyncRegionState(scene.read);
  const view = scene.view;
  const mark = sceneMark(view, region.status === "reading");
  const couldNotBeRead = (
    <SceneProblem
      reason={scene.readRefused ? STATUS_NEEDS_VIDEOS_VIEW : statusNotRead("scene")}
      coveLinks={coveLinks}
      onTryAgain={scene.readRefused ? null : scene.readAgain}
    />
  );

  return (
    <>
      <fieldset
        ref={heading}
        aria-label={
          mark === null ? WHISPARR_LOGO_NAME : `${WHISPARR_LOGO_NAME}, ${describeMark(mark).label}`
        }
        tabIndex={-1}
        className="flex min-w-0 items-center justify-between focus:outline-none"
      >
        <h3>
          <WhisparrHeading className="text-sm font-semibold uppercase tracking-wide text-muted" />
        </h3>
        {mark !== null && <MarkChip mark={mark} />}
      </fieldset>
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
    </>
  );
}

function describeMark(mark: SceneMark): StateDescription {
  return mark === "notLinked" ? NOT_LINKED_MARKER : STATE_VOCABULARY[mark];
}

function MarkChip({ mark }: Readonly<{ mark: SceneMark }>) {
  return mark === "notLinked" ? <NotLinkedChip /> : <StateChip state={mark} />;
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
  const setup = useSetup().state;
  const keyRefused = view.refusal === "didNotReachWhisparr" ? keyRefusedSentence(setup) : null;
  const refusal = keyRefused ?? sceneReadRefusal(view.refusal, view.source);
  // Reading again needs the same permission the refused read needed.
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
          coveLinks={coveLinks}
          onTryAgain={scene.readRefused ? null : scene.readAgain}
        />
      )}
      {refusal === null ? (
        <ReadScene
          scene={scene}
          view={view}
          coveLinks={coveLinks}
          canChange={canChange}
          setup={setup}
          tryAgain={tryAgain}
        />
      ) : (
        <SceneProblem
          reason={refusal}
          coveLinks={coveLinks}
          // Every other refusal answers the same way when asked again.
          onTryAgain={
            view.refusal === "didNotReachWhisparr" && keyRefused === null ? tryAgain : null
          }
        />
      )}
    </>
  );
}
