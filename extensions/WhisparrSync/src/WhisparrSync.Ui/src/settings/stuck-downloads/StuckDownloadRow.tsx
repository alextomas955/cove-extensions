import { useEffect, useEffectEvent, useRef, type ReactNode } from "react";
import { useMutation, useQuery } from "@tanstack/react-query";
import { ExternalLink } from "lucide-react";

import {
  whisparrSyncGetStuckImportOptions,
  whisparrSyncGetStuckImportQueryKey,
  whisparrSyncImportStuckDownloadMutation,
  type StuckDownload,
  type StuckDownloadScene,
} from "../../wire";
import { OWN_FEEDBACK } from "../../common/lib/ownFeedback";
import { pressOf } from "../../common/lib/press";
import { OPENS_IN_A_NEW_TAB, whisparrsReason } from "../../common/ui/copy";
import { DisabledControl } from "../../common/ui/DisabledControl";
import { Mark } from "../../common/ui/MarkedLine";
import { noticeTextOf } from "../../common/ui/Notice";
import { PlaceSentence } from "../../common/ui/PlaceSentence";
import { AtTheSource, SceneCover } from "../../common/ui/SceneAtSource";
import { matchedWords } from "./matchedWords";
import {
  STUCK_CAN_TAKE_A_MINUTE,
  STUCK_DATE,
  STUCK_DOWNLOAD,
  STUCK_IMPORT,
  STUCK_IMPORTED,
  STUCK_IMPORTING,
  STUCK_LEFT,
  STUCK_NO_ANSWER,
  STUCK_NO_SCENE,
  STUCK_NOT_A_SCENE,
  STUCK_PERFORMERS,
  STUCK_SCENE,
  STUCK_SCENE_HAS_FILE,
  STUCK_STUDIO,
  WHISPARRS_QUEUE,
} from "./stuckCopy";
import { rowState, wasTaken, type RowState } from "./stuckRows";

const PROGRESS_INTERVAL_MS = 2_000;

// Inline, because Cove's Tailwind never scans this bundle. The first column is wider from the width
// at which the buttons stand beside the text.
const COLUMNS = { gridTemplateColumns: "clamp(7rem, (100vw - 40rem) * 999, 8rem) minmax(0, 1fr)" };
const ANYWHERE = { overflowWrap: "anywhere" } as const;

const LABEL_CLASS =
  "bg-background px-3 py-1.5 text-xs font-medium uppercase tracking-wide text-muted";
const VALUE_CLASS = "min-w-0 border-l border-border/40 px-3 py-1.5 text-sm";
const LINE_CLASS = "order-2 w-full border-t border-border/40 px-3 sm:order-none";
const BUTTON_SIZE_CLASS =
  "min-h-10 flex-1 items-center justify-center gap-1.5 rounded-md py-1.5 text-sm focus:outline-none focus:ring-2 focus:ring-accent sm:min-h-0 sm:flex-none";

export function StuckDownloadRow({
  download,
  isListed,
  whisparrBase,
  reason,
  onChange,
}: Readonly<{
  download: StuckDownload;
  /** False once the download left the list. */
  isListed: boolean;
  whisparrBase: string;
  /** Why nothing can be imported now, or null. */
  reason: string | null;
  /** Called after each change of what the row shows. */
  onChange: (downloadId: string, state: RowState) => void;
}>) {
  const { downloadId, name, scene } = download;
  const row = useRef<HTMLLIElement>(null);
  const { state, noAnswer, importInto } = useStuckImport(downloadId, onChange);
  const title = scene?.title ?? name;
  const importable = isListed && download.mayImport && !(state.kind === "refused" && state.final);

  return (
    <li
      ref={row}
      tabIndex={-1}
      aria-label={title}
      className="overflow-hidden rounded-xl border border-border bg-card outline-none"
    >
      {/* Mounted for the life of the row, so each change of it is announced. */}
      <p role="status" aria-live="polite" className="sr-only">
        {announced(state, isListed, title)}
      </p>
      {state.kind === "importing" || state.kind === "imported" ? (
        <DecidedLine
          isImported={state.kind === "imported"}
          noAnswer={noAnswer}
          title={title}
          coverUrl={scene?.coverUrl ?? null}
        />
      ) : (
        <div className="flex flex-wrap items-stretch">
          <div className="grid w-full min-w-0 sm:w-auto sm:flex-1" style={COLUMNS}>
            <div className={LABEL_CLASS}>{STUCK_DOWNLOAD}</div>
            <p className={`${VALUE_CLASS} font-mono text-secondary`} style={ANYWHERE}>
              <DownloadName name={name} scene={scene} />
            </p>
            {scene === null ? (
              <NoSceneCells text={download.isNotAScene ? STUCK_NOT_A_SCENE : STUCK_NO_SCENE} />
            ) : (
              <SceneCells scene={scene} />
            )}
          </div>
          <div className="order-3 flex w-full items-center justify-end gap-2 border-t border-border px-3 py-3 sm:order-none sm:w-auto sm:border-t-0 sm:px-4 sm:py-2">
            <a
              href={`${whisparrBase.replace(/\/$/, "")}/activity/queue`}
              target="_blank"
              rel="noreferrer"
              className={`inline-flex ${BUTTON_SIZE_CLASS} border border-border bg-surface px-2.5 text-secondary hover:bg-card-hover hover:text-foreground`}
            >
              {WHISPARRS_QUEUE}
              <ExternalLink className="h-3.5 w-3.5 shrink-0" aria-hidden="true" />
              <span className="sr-only"> {OPENS_IN_A_NEW_TAB}</span>
            </a>
            {importable && scene !== null && (
              <DisabledControl
                name={STUCK_IMPORT}
                nameSuffix={title}
                variant="plain"
                reason={reason}
                className={`${BUTTON_SIZE_CLASS} bg-accent px-3 font-medium text-white hover:bg-accent-hover aria-disabled:opacity-60`}
                onClick={() => {
                  // The pressed control leaves the row, which would drop the keyboard's place.
                  row.current?.focus();
                  importInto(scene.id);
                }}
              />
            )}
          </div>
          <BottomLine
            state={state}
            text={isListed ? reasonOf(download) : STUCK_LEFT}
            isListed={isListed}
            whisparrBase={whisparrBase}
          />
        </div>
      )}
    </li>
  );
}

/** The import of one download, from the press until Whisparr has ended it. */
function useStuckImport(
  downloadId: string,
  onChange: (downloadId: string, state: RowState) => void,
) {
  const sending = useMutation({
    ...whisparrSyncImportStuckDownloadMutation(),
    meta: OWN_FEEDBACK,
  });
  const press = pressOf(sending);
  const progressOf = { path: { sceneId: sending.variables?.body.sceneId ?? 0 } };
  const progress = useQuery({
    ...whisparrSyncGetStuckImportOptions(progressOf),
    // Each press asks anew, so an earlier answer never stands for this one.
    queryKey: [...whisparrSyncGetStuckImportQueryKey(progressOf), sending.submittedAt] as never,
    enabled: wasTaken(press),
    refetchInterval: ({ state }) =>
      state.data?.state === "imported" || state.data?.state === "notImported"
        ? false
        : PROGRESS_INTERVAL_MS,
  });
  const state = rowState(press, progress.data);

  const reportChange = useEffectEvent(() => {
    onChange(downloadId, state);
  });
  useEffect(() => {
    if (press.kind !== "atRest") reportChange();
    // The time too, because an answer that comes at once leaves both kinds as they were.
  }, [sending.submittedAt, press.kind, state.kind]);

  return {
    state,
    noAnswer: progress.isError || progress.data?.state === "notRead",
    importInto: (sceneId: number) => {
      sending.mutate({ body: { downloadId, sceneId } });
    },
  };
}

/** What is left of an entry once the user decided it. */
function DecidedLine({
  isImported,
  noAnswer,
  title,
  coverUrl,
}: Readonly<{
  isImported: boolean;
  /** Whisparr was asked how the import goes, and did not answer. */
  noAnswer: boolean;
  title: string;
  coverUrl: string | null;
}>) {
  return (
    <div className="flex items-center gap-3 px-3 py-2">
      <span aria-hidden="true" className="block aspect-video w-14 shrink-0 overflow-hidden rounded">
        <SceneCover coverUrl={coverUrl} title={title} />
      </span>
      <div className="flex min-w-0 flex-1 flex-wrap items-center gap-x-3">
        <p className="flex items-center gap-2 text-sm text-foreground">
          <Mark mark={isImported ? "done" : "busy"} className="h-4 w-4 shrink-0" />
          <span>{isImported ? STUCK_IMPORTED : STUCK_IMPORTING}</span>
        </p>
        <span className="min-w-0 truncate text-xs text-secondary">{title}</span>
      </div>
      {!isImported && (
        <span className="shrink-0 pr-1 text-xs text-secondary">
          {noAnswer ? STUCK_NO_ANSWER : STUCK_CAN_TAKE_A_MINUTE}
        </span>
      )}
    </div>
  );
}

function announced(state: RowState, isListed: boolean, title: string): string {
  switch (state.kind) {
    case "open":
      return "";
    case "importing":
      return `${STUCK_IMPORTING} ${title}`;
    case "imported":
      return `${STUCK_IMPORTED} ${title}`;
    case "refused":
      return `${title}. ${isListed ? state.sentence : STUCK_LEFT}`;
  }
}

function DownloadName({
  name,
  scene,
}: Readonly<{ name: string; scene: StuckDownloadScene | null }>) {
  if (scene === null) return <Breakable text={name} />;
  return matchedWords(name, scene).map(({ at, text, matched }) =>
    matched ? (
      <mark key={at} className="rounded bg-accent/15 text-foreground">
        <Breakable text={text} />
      </mark>
    ) : (
      <Breakable key={at} text={text} />
    ),
  );
}

/** A long name breaks after a separator where it can, and not inside a word. */
function Breakable({ text }: Readonly<{ text: string }>) {
  const parts: ReactNode[] = [];
  let at = 0;
  for (const part of text.split(/(?<=[._-])/)) {
    if (at > 0) parts.push(<wbr key={at} />);
    parts.push(part);
    at += part.length;
  }
  return <>{parts}</>;
}

function NoSceneCells({ text }: Readonly<{ text: string }>) {
  return (
    <>
      <div className={`${LABEL_CLASS} border-t border-border/40`}>{STUCK_SCENE}</div>
      <div className={`${VALUE_CLASS} border-t text-secondary`}>{text}</div>
    </>
  );
}

function SceneCells({ scene }: Readonly<{ scene: StuckDownloadScene }>) {
  const { title, url, coverUrl, releaseDate, studioName, performers } = scene;
  const provider = scene.sourceName ?? "";
  return (
    <>
      <div className="border-t border-border/40 bg-background">
        <AtTheSource url={url} title={title} provider={provider} hidden className="block">
          <span className="block aspect-video overflow-hidden bg-surface">
            <SceneCover coverUrl={coverUrl} title={title} />
          </span>
        </AtTheSource>
      </div>
      <div className={`${VALUE_CLASS} border-t text-foreground`} style={ANYWHERE}>
        <h4 className="text-sm font-medium text-foreground">
          <AtTheSource
            url={url}
            title={title}
            provider={provider}
            className="text-foreground hover:text-accent"
            mark={
              <ExternalLink className="ml-1 inline h-3.5 w-3.5 text-muted" aria-hidden="true" />
            }
          >
            {title}
          </AtTheSource>
        </h4>
        <p className="flex flex-wrap gap-x-3">
          {releaseDate !== null && <Named name={STUCK_DATE}>{releaseDate}</Named>}
          {studioName !== null && <Named name={STUCK_STUDIO}>{studioName}</Named>}
        </p>
        {performers.length > 0 && (
          <p>
            <Named name={STUCK_PERFORMERS}>{performers.join(", ")}</Named>
          </p>
        )}
      </div>
    </>
  );
}

function Named({ name, children }: Readonly<{ name: string; children: ReactNode }>) {
  return (
    <span>
      <span className="sr-only">{name} </span>
      {children}
    </span>
  );
}

function reasonOf({ scene, reason }: StuckDownload): string | null {
  if (scene?.hasFile === true) return STUCK_SCENE_HAS_FILE;
  return reason === null ? null : whisparrsReason(reason);
}

/** A refused import says why, in place of the reason that Whisparr gave for the wait. */
function BottomLine({
  state,
  text,
  isListed,
  whisparrBase,
}: Readonly<{ state: RowState; text: string | null; isListed: boolean; whisparrBase: string }>) {
  return isListed && state.kind === "refused" ? (
    <Refusal sentence={state.sentence} whisparrBase={whisparrBase} />
  ) : (
    <Reason text={text} />
  );
}

function Reason({ text }: Readonly<{ text: string | null }>) {
  return text === null ? null : (
    <p className={`${LINE_CLASS} py-1.5 text-xs text-secondary`}>
      <span className="line-clamp-4" style={ANYWHERE} title={text}>
        {text}
      </span>
    </p>
  );
}

function Refusal({ sentence, whisparrBase }: Readonly<{ sentence: string; whisparrBase: string }>) {
  const { title, body } = noticeTextOf(sentence);
  return (
    <p className={`${LINE_CLASS} flex items-start gap-2 py-2 text-sm text-secondary`}>
      <Mark mark="problem" className="mt-0.5 h-4 w-4 shrink-0" />
      <span className="min-w-0" style={ANYWHERE}>
        <span className="font-medium text-foreground">{title}.</span>{" "}
        {body !== null && <PlaceSentence sentence={body} whisparrBase={whisparrBase} />}
      </span>
    </p>
  );
}
