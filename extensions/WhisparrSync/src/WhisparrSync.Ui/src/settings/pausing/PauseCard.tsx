import { useState, type ReactNode } from "react";
import { SectionCard, StatusText, SUBTITLE_CLASS } from "@cove-extensions/ui-shared";

import type { DownloadsPauseState, DownloadsPauseView } from "../../wire";
import { AsyncRegion } from "../../common/ui/AsyncRegion";
import { deriveAsyncRegionState } from "../../common/ui/asyncRead";
import { READ_IS_STALE, TRY_AGAIN, WAITING_FOR_WHISPARR } from "../../common/ui/copy";
import { DisabledControl } from "../../common/ui/DisabledControl";
import { Mark } from "../../common/ui/MarkedLine";
import { OutcomeLine } from "../../common/ui/OutcomeLine";
import { PlaceSentence } from "../../common/ui/PlaceSentence";
import { RefusalNotice } from "../../common/ui/RefusalNotice";
import { useKeptFocus } from "../useKeptFocus";
import {
  OWN_READ_FAILED,
  pauseOutcome,
  pauseStatus,
  type PauseAsk,
  type PauseStatus,
} from "./pause";
import { PAUSE_AGAIN, PAUSE_DOWNLOADS, PAUSE_REACH, RESUME_DOWNLOADS } from "./pauseCopy";
import { PauseQuestion } from "./PauseQuestion";
import type { UseDownloadsPause } from "./useDownloadsPause";

interface PauseControl {
  readonly ask: PauseAsk;
  readonly name: string;
  readonly variant: "primary" | "ghost";
  /** False for a press that carries on with a pause that was confirmed. */
  readonly asksFirst: boolean;
}

const PAUSE: PauseControl = {
  ask: "pause",
  name: PAUSE_DOWNLOADS,
  variant: "ghost",
  asksFirst: true,
};

const RESUME: PauseControl = {
  ask: "resume",
  name: RESUME_DOWNLOADS,
  variant: "primary",
  asksFirst: true,
};

/** Cove cannot turn on again what it did not turn off, and offers a new read where nothing is known. */
const CONTROLS: Record<DownloadsPauseState, readonly PauseControl[]> = {
  running: [PAUSE],
  partlyPaused: [
    { ask: "pause", name: PAUSE_AGAIN, variant: "primary", asksFirst: false },
    { ...RESUME, variant: "ghost" },
  ],
  paused: [RESUME],
  offInWhisparr: [],
  noIndexers: [],
  notRead: [],
};

export function PauseCard({
  downloads,
  whisparrBase,
}: Readonly<{ downloads: UseDownloadsPause; whisparrBase: string }>) {
  const { view } = downloads;
  const tryAgain = (
    <DisabledControl
      name={TRY_AGAIN}
      variant="ghost"
      reason={downloads.read.reading ? WAITING_FOR_WHISPARR : null}
      busy={downloads.read.reading}
      onClick={downloads.readAgain}
    />
  );

  return (
    <SectionCard title={PAUSE_DOWNLOADS} description={PAUSE_REACH}>
      <AsyncRegion
        state={deriveAsyncRegionState(downloads.read)}
        outageNotice={<RefusalNotice reason={READ_IS_STALE} />}
        content={
          view === null ? null : (
            <Paused downloads={downloads} view={view} whisparrBase={whisparrBase}>
              {tryAgain}
            </Paused>
          )
        }
        failed={
          <div className="space-y-4">
            <StatusLines status={OWN_READ_FAILED} whisparrBase={whisparrBase} />
            <div>{tryAgain}</div>
          </div>
        }
      />
    </SectionCard>
  );
}

function StatusLines({
  status,
  whisparrBase,
}: Readonly<{ status: PauseStatus; whisparrBase: string }>) {
  return (
    <div role="status" aria-live="polite" className="flex items-start gap-2 text-sm text-secondary">
      <Mark mark={status.mark} className="mt-0.5 h-4 w-4 shrink-0" />
      <div className="min-w-0 space-y-1">
        <h4 className={SUBTITLE_CLASS}>{status.title}</h4>
        {status.detail !== null && (
          <p>
            <PlaceSentence sentence={status.detail} whisparrBase={whisparrBase} />
          </p>
        )}
        {status.note !== null && <p>{status.note}</p>}
      </div>
    </div>
  );
}

function Paused({
  downloads,
  view,
  whisparrBase,
  children: tryAgain,
}: Readonly<{
  downloads: UseDownloadsPause;
  view: DownloadsPauseView;
  whisparrBase: string;
  children: ReactNode;
}>) {
  const { press, act } = downloads;
  const [confirming, setConfirming] = useState<PauseAsk | null>(null);
  const sent = press.kind === "inFlight" ? press.sent : null;
  const said = pauseOutcome(press, view);
  const controls = CONTROLS[view.state];
  const settled = press.kind === "answered" && controls.length < 2;
  const card = useKeptFocus(settled, said !== null);

  return (
    <div ref={card} tabIndex={-1} className="space-y-4 outline-none">
      <StatusLines status={pauseStatus(view)} whisparrBase={whisparrBase} />

      <div>
        <div className="flex flex-wrap items-center gap-3" aria-busy={sent !== null}>
          {/* The first control keeps its place, and so its focus, when a press changes its name. */}
          {controls.map(({ ask, name, variant, asksFirst }, place) => (
            <DisabledControl
              key={place} // NOSONAR
              name={name}
              variant={variant}
              reason={sent === null ? null : WAITING_FOR_WHISPARR}
              busy={sent === ask}
              onClick={() => (asksFirst ? setConfirming(ask) : act(ask))}
            />
          ))}
          {view.state === "notRead" && tryAgain}
          {sent !== null && (
            <p>
              <StatusText kind="muted">{WAITING_FOR_WHISPARR}</StatusText>
            </p>
          )}
        </div>
        <OutcomeLine
          outcome={said}
          whisparrBase={whisparrBase}
          className={said === null ? undefined : "mt-3"}
        />
      </div>

      {confirming !== null && (
        <PauseQuestion
          ask={confirming}
          onConfirm={() => {
            setConfirming(null);
            act(confirming);
          }}
          onCancel={() => setConfirming(null)}
        />
      )}
    </div>
  );
}
