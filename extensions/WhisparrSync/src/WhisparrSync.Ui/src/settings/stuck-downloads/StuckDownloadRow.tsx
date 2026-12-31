import { useEffect, useRef, useState, type ReactNode } from "react";
import { useQuery } from "@tanstack/react-query";
import { ExternalLink } from "lucide-react";

import {
  whisparrSyncGetStuckAfterRejectOptions,
  type StuckDownload,
  type StuckDownloadScene,
} from "../../wire";
import { whisparrsReason } from "../../common/ui/copy";
import { DisabledControl } from "../../common/ui/DisabledControl";
import { Mark } from "../../common/ui/MarkedLine";
import { noticeTextOf } from "../../common/ui/Notice";
import { PlaceSentence } from "../../common/ui/PlaceSentence";
import { PortaledConfirm } from "../../common/ui/PortaledConfirm";
import { AtTheSource, SceneCover } from "../../common/ui/SceneAtSource";
import { matchedWords } from "./matchedWords";
import {
  STUCK_CAN_TAKE_A_MINUTE,
  STUCK_DATE,
  STUCK_DOWNLOAD,
  STUCK_FILE_DELETED,
  STUCK_FILE_KEPT,
  STUCK_IMPORT,
  STUCK_IMPORTED,
  STUCK_IMPORTING,
  STUCK_LEFT,
  STUCK_NO_ANSWER,
  STUCK_NO_SCENE,
  STUCK_NOT_A_SCENE,
  STUCK_PERFORMERS,
  STUCK_REJECT,
  STUCK_REJECT_TITLE,
  STUCK_REJECTED,
  STUCK_REJECTING,
  STUCK_SCENE,
  STUCK_SCENE_HAS_FILE,
  STUCK_STUDIO,
  stuckRejectQuestion,
} from "./stuckCopy";
import type { RowState } from "./stuckRows";
import { useStuckDecision } from "./useStuckDecision";
import { WhisparrsQueueLink } from "./WhisparrsQueueLink";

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
const OUTLINED_CLASS =
  "border border-border bg-surface text-secondary hover:bg-card-hover hover:text-foreground";

export function StuckDownloadRow({
  download,
  isListed,
  whisparrBase,
  reason,
  mayDeleteFiles,
  onChange,
}: Readonly<{
  download: StuckDownload;
  /** False once the download left the list. */
  isListed: boolean;
  whisparrBase: string;
  /** Why nothing can be changed now, or null. */
  reason: string | null;
  /** Whether the account may have a rejected file deleted. */
  mayDeleteFiles: boolean;
  /** Called after each change of what the row shows. */
  onChange: (downloadId: string, state: RowState) => void;
}>) {
  const { downloadId, name, heldId, scene } = download;
  const row = useRef<HTMLLIElement>(null);
  // For which scene the question was asked. The list is read again under the open question, and an answer
  // must not count for another scene.
  const [asksFor, setAsksFor] = useState<number | null>(null);
  if (asksFor !== null && asksFor !== heldId) setAsksFor(null);
  const { state, noAnswer, importInto, reject } = useStuckDecision(downloadId, onChange);
  const title = scene?.title ?? name;
  const decided = decidedOf(state, noAnswer);
  const isDecided = decided !== null;
  const importable = isListed && download.mayImport && !(state.kind === "refused" && state.final);

  // The pressed control leaves the row then, which would drop the keyboard's place.
  useEffect(() => {
    if (isDecided) row.current?.focus();
  }, [isDecided]);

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
      {decided !== null ? (
        <DecidedLine {...decided} title={title} coverUrl={scene?.coverUrl ?? null} />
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
            {isListed && heldId !== null && (
              <DisabledControl
                name={STUCK_REJECT}
                nameSuffix={title}
                variant="plain"
                reason={reason}
                className={`${BUTTON_SIZE_CLASS} ${OUTLINED_CLASS} px-3 aria-disabled:opacity-60`}
                onClick={() => {
                  setAsksFor(heldId);
                }}
              />
            )}
            {importable && scene !== null ? (
              <DisabledControl
                name={STUCK_IMPORT}
                nameSuffix={title}
                variant="plain"
                reason={reason}
                className={`${BUTTON_SIZE_CLASS} bg-accent px-3 font-medium text-white hover:bg-accent-hover aria-disabled:opacity-60`}
                onClick={() => {
                  importInto(scene.id);
                }}
              />
            ) : (
              <WhisparrsQueueLink
                whisparrBase={whisparrBase}
                className={`${BUTTON_SIZE_CLASS} ${OUTLINED_CLASS} px-2.5`}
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
      {asksFor !== null && (
        <RejectQuestion
          downloadId={downloadId}
          mayDeleteFiles={mayDeleteFiles}
          onConfirm={(deleteFiles) => {
            setAsksFor(null);
            reject({ heldId: asksFor, deleteFiles });
          }}
          onCancel={() => {
            setAsksFor(null);
          }}
        />
      )}
    </li>
  );
}

function RejectQuestion({
  downloadId,
  mayDeleteFiles,
  onConfirm,
  onCancel,
}: Readonly<{
  downloadId: string;
  mayDeleteFiles: boolean;
  onConfirm: (deleteFiles: boolean) => void;
  onCancel: () => void;
}>) {
  const { data, isError } = useQuery({
    ...whisparrSyncGetStuckAfterRejectOptions({ query: { downloadId } }),
    // The user can change Whisparr between two questions, so no answer is kept for the next one.
    gcTime: 0,
  });
  return (
    <PortaledConfirm
      label={STUCK_REJECT}
      title={STUCK_REJECT_TITLE}
      message={stuckRejectQuestion(isError ? { search: "unknown", title: "" } : (data ?? null))}
      destructive
      showDeleteFile={mayDeleteFiles}
      onConfirm={(options) => {
        onConfirm(options?.deleteFile === true);
      }}
      onCancel={onCancel}
    />
  );
}

interface Decided {
  readonly isDone: boolean;
  readonly label: string;
  /** Null draws nothing beside it. */
  readonly note: string | null;
}

/** Null where the user still has to decide. `noAnswer` is about the end of an import. */
function decidedOf(state: RowState, noAnswer: boolean): Decided | null {
  switch (state.kind) {
    case "open":
    case "refused":
      return null;
    case "importing":
      return {
        isDone: false,
        label: STUCK_IMPORTING,
        note: noAnswer ? STUCK_NO_ANSWER : STUCK_CAN_TAKE_A_MINUTE,
      };
    case "imported":
      return { isDone: true, label: STUCK_IMPORTED, note: null };
    case "rejecting":
      return { isDone: false, label: STUCK_REJECTING, note: null };
    case "rejected":
      return {
        isDone: true,
        label: STUCK_REJECTED,
        note: state.filesDeleted ? STUCK_FILE_DELETED : STUCK_FILE_KEPT,
      };
  }
}

/** What is left of an entry once the user decided it. */
function DecidedLine({
  isDone,
  label,
  note,
  title,
  coverUrl,
}: Readonly<Decided & { title: string; coverUrl: string | null }>) {
  return (
    <div className="flex items-center gap-3 px-3 py-2">
      <span aria-hidden="true" className="block aspect-video w-14 shrink-0 overflow-hidden rounded">
        <SceneCover coverUrl={coverUrl} title={title} />
      </span>
      <div className="flex min-w-0 flex-1 flex-wrap items-center gap-x-3">
        <p className="flex items-center gap-2 text-sm text-foreground">
          <Mark mark={isDone ? "done" : "busy"} className="h-4 w-4 shrink-0" />
          <span>{label}</span>
        </p>
        <span className="min-w-0 truncate text-xs text-secondary">{title}</span>
      </div>
      {note !== null && <span className="shrink-0 pr-1 text-xs text-secondary">{note}</span>}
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
    case "rejecting":
      return `${STUCK_REJECTING} ${title}`;
    case "rejected":
      return `${STUCK_REJECTED} ${title}. ${state.filesDeleted ? STUCK_FILE_DELETED : STUCK_FILE_KEPT}`;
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

/** A refused press says why, in place of the reason that Whisparr gave for the wait. */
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
