import { useEffect, useRef, useState } from "react";
import { Check, ExternalLink } from "lucide-react";
import { formatFileSize } from "@cove/runtime/components";
import { StatusPill } from "@cove-extensions/ui-shared";

import type { FoundRelease, ReleaseDownloadResult } from "../../wire";
import type { Press } from "../lib/press";
import { describeRefusal } from "../lib/refusal";
import { useReleaseDownload, type ReleasesPlace } from "../lib/useReleases";
import { Breakable } from "./Breakable";
import { PRESS_WAS_REFUSED, WAITING_FOR_WHISPARR, whisparrsReason } from "./copy";
import { DisabledControl, WIDE_ON_A_PHONE } from "./DisabledControl";
import { MarkedLine } from "./MarkedLine";
import { OutcomeLine, type Outcome } from "./OutcomeLine";
import { FOCUS_RING, IN_TEXT_LINK_CLASS } from "./PlaceSentence";
import { PortaledConfirm } from "./PortaledConfirm";
import { reach } from "./reach";
import {
  ageOf,
  DOWNLOAD,
  DOWNLOAD_NOT_CONFIRMED,
  downloadedBefore,
  downloadQuestion,
  MATCHED_TO_ANOTHER_SCENE,
  MATCHED_TO_THIS_SCENE,
  NOT_DOWNLOADED,
  notDownloadedWhilePaused,
  openAt,
  otherDate,
  peersOf,
  sameFacts,
  SEARCH_AGAIN,
  SENT,
  sentToTheClient,
  WHISPARR_ACCEPTS,
  WHISPARR_REFUSES,
} from "./releasesCopy";

const WRAPS_ANYWHERE = { overflowWrap: "anywhere" } as const;

export interface SceneToDownload {
  /** Null where Whisparr has none. */
  readonly title: string | null;
  readonly hasFile: boolean;
  /** A video of the library can be this scene. */
  readonly mayBeOwned: boolean;
  /** The source that video has no ID from. */
  readonly provider: string;
}

export function ReleaseRow({
  release,
  searchId,
  place,
  scene,
  now,
  canResume,
  onSent,
  onSearchAgain,
}: Readonly<{
  release: FoundRelease;
  searchId: string | null;
  place: ReleasesPlace;
  scene: SceneToDownload;
  now: number;
  /** Whether the account can resume paused downloads. */
  canResume: boolean;
  onSent: () => void;
  onSearchAgain: () => void;
}>) {
  const { press, download } = useReleaseDownload(
    place,
    { searchId, releaseId: release.id },
    onSent,
  );
  const [asks, setAsks] = useState(false);
  const line = useRef<HTMLDivElement>(null);
  const sending = press.kind === "inFlight" || release.sending === "sending";
  const sent = release.sending === "sent";
  const gone = press.kind === "answered" && press.answer.outcome === "listIsTooOld";
  const outcome = sending ? null : outcomeOf(press, release, place.on, canResume);
  const question = downloadQuestion(release, scene);

  // The button goes once the release is sent, which would drop the keyboard's place.
  useEffect(() => {
    if (sent && press.kind === "answered" && document.activeElement === document.body) {
      line.current?.focus({ preventScroll: true });
    }
  }, [sent, press.kind]);

  return (
    <li className="flex flex-col gap-3 rounded-xl border border-border bg-card p-3 sm:flex-row sm:justify-between">
      <div className="min-w-0 flex-1 space-y-2">
        <h4 className="font-mono text-sm text-foreground" style={WRAPS_ANYWHERE}>
          <Breakable text={release.title} />
        </h4>
        <ReleaseFigures release={release} now={now} />
        <WhatIsKnown release={release} />
        <WhisparrsVerdict rejections={release.rejections} />
        <div ref={line} tabIndex={-1} className="focus:outline-none">
          {/* Not in the live region: the button has the focus and says the same. */}
          {sending && <MarkedLine mark="busy" sentence={WAITING_FOR_WHISPARR} size="sm" />}
          <OutcomeLine outcome={outcome} size="sm" />
        </div>
      </div>
      <div className="shrink-0">
        {sent ? (
          <StatusPill variant="green" icon={<Check className="h-3.5 w-3.5" aria-hidden="true" />}>
            {SENT}
          </StatusPill>
        ) : (
          <DisabledControl
            name={gone ? SEARCH_AGAIN : DOWNLOAD}
            nameSuffix={gone ? undefined : release.title}
            variant="ghost"
            reason={sending ? WAITING_FOR_WHISPARR : null}
            className={WIDE_ON_A_PHONE}
            onClick={gone ? onSearchAgain : () => setAsks(true)}
          />
        )}
      </div>
      {asks && (
        <PortaledConfirm
          label={question.confirm}
          title={question.title}
          message={question.message}
          destructive={question.destructive}
          overADialog
          onConfirm={() => {
            setAsks(false);
            download();
          }}
          onCancel={() => setAsks(false)}
        />
      )}
    </li>
  );
}

function ReleaseFigures({ release, now }: Readonly<{ release: FoundRelease; now: number }>) {
  const figures = {
    quality: release.quality,
    size: release.sizeBytes === null ? null : formatFileSize(release.sizeBytes),
    age: release.publishedAt === null ? null : ageOf(release.publishedAt, now),
    peers: peersOf(release),
  };
  return (
    <div className="flex flex-wrap items-center gap-x-4 gap-y-1 text-xs text-secondary">
      {Object.entries(figures).map(
        ([name, figure]) =>
          figure !== null && (
            <span key={name} className="whitespace-nowrap">
              {figure}
            </span>
          ),
      )}
      <IndexerPage release={release} />
    </div>
  );
}

function IndexerPage({
  release: { indexer, pageUrl, title },
}: Readonly<{ release: FoundRelease }>) {
  if (indexer === null || pageUrl === null) {
    return indexer !== null && <span>{indexer}</span>;
  }
  return (
    <a
      href={pageUrl}
      target="_blank"
      rel="noreferrer"
      className={`inline-flex items-center gap-1 ${IN_TEXT_LINK_CLASS} ${FOCUS_RING}`}
      style={reach(14)}
    >
      <span>
        {openAt(indexer)}
        <span className="sr-only">: {title}</span>
      </span>
      <ExternalLink className="h-3 w-3 shrink-0" aria-hidden="true" />
    </a>
  );
}

function WhatIsKnown({ release }: Readonly<{ release: FoundRelease }>) {
  const fits = release.match !== "other";
  if (!fits && release.downloadedAt === null) return null;
  return (
    <div className="space-y-1">
      {fits && <WhyItFits release={release} />}
      {release.downloadedAt !== null && (
        <MarkedLine
          mark="problem"
          sentence={downloadedBefore(release.downloadedAt, release.downloadFailed)}
          size="sm"
        />
      )}
    </div>
  );
}

function WhyItFits({ release }: Readonly<{ release: FoundRelease }>) {
  const same = sameFacts(release.facts);
  return (
    <>
      {release.facts.includes("matchedByWhisparr") && (
        <MarkedLine mark="done" sentence={MATCHED_TO_THIS_SCENE} size="sm" />
      )}
      {same !== null && <MarkedLine mark="done" sentence={same} size="sm" />}
      {release.otherDate !== null && (
        <MarkedLine mark="problem" sentence={otherDate(release.otherDate)} size="sm" />
      )}
      {release.matchedToAnotherScene && (
        <MarkedLine mark="problem" sentence={MATCHED_TO_ANOTHER_SCENE} size="sm" />
      )}
    </>
  );
}

function WhisparrsVerdict({ rejections }: Readonly<{ rejections: readonly string[] }>) {
  if (rejections.length === 0) {
    return <p className="text-sm text-secondary">{WHISPARR_ACCEPTS}</p>;
  }
  return (
    <div className="text-sm text-secondary">
      <p>{WHISPARR_REFUSES}</p>
      <ul className="list-disc pl-5">
        {[...new Set(rejections)].map((rejection) => (
          <li key={rejection} style={WRAPS_ANYWHERE}>
            {rejection}
          </li>
        ))}
      </ul>
    </div>
  );
}

const problem = (sentence: string): Outcome => ({ mark: "problem", sentence });

function outcomeOf(
  press: Press<void, ReleaseDownloadResult>,
  { sending }: FoundRelease,
  on: ReleasesPlace["on"],
  canResume: boolean,
): Outcome | null {
  if (sending === "sent") return { mark: "done", sentence: sentToTheClient(on) };
  if (sending === "notConfirmed") return problem(DOWNLOAD_NOT_CONFIRMED);
  if (press.kind === "refused") return problem(PRESS_WAS_REFUSED[press.by]);
  if (press.kind === "unanswered") return problem(NOT_DOWNLOADED.cove);
  return press.kind === "answered" ? answerLine(press.answer, canResume) : null;
}

function answerLine(answer: ReleaseDownloadResult, canResume: boolean): Outcome | null {
  const because = (sentence: string) =>
    problem(answer.reason === null ? sentence : `${sentence}\n${whisparrsReason(answer.reason)}`);
  switch (answer.outcome) {
    case "sent":
    case "alreadySent":
    case "notConfirmed":
      return null;
    case "listIsTooOld":
      return problem(NOT_DOWNLOADED.listIsTooOld);
    case "couldNotBeSent":
      return because(NOT_DOWNLOADED.notSent);
    case "downloadClientDidNotTakeIt":
      return because(NOT_DOWNLOADED.client);
    case "refused":
      switch (answer.refusal) {
        case "downloadsPaused":
          return problem(notDownloadedWhilePaused(canResume));
        case "sceneIsExcluded":
          return problem(NOT_DOWNLOADED.excluded);
        case "didNotReachWhisparr":
          return problem(NOT_DOWNLOADED.unreachable);
        case "instanceRefused":
          return because(NOT_DOWNLOADED.refused);
        default:
          return problem(
            describeRefusal({ kind: answer.refusal }, { kind: "scene", source: null }, "action") ??
              NOT_DOWNLOADED.refused,
          );
      }
  }
}
