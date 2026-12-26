/**
 * The Cove library folders, each with the path Whisparr reaches it at. The setup card lists the ones
 * a root folder check asks a path for, and the Library paths row of the connection card lists all.
 *
 * A folder that needs something shows why, and what can be done about it, at once. Every other
 * folder that can take a path opens its field in place.
 */
import {
  CardSection,
  Field,
  HELPER_CLASS,
  INPUT_CLASS,
  StatusPill,
  VALUE_MONO_CLASS,
} from "@cove-extensions/ui-shared";
import { useEffect, useId, useRef } from "react";

import type { FolderAgreementRootLine } from "../wire";
import { DisabledControl } from "../common/ui/DisabledControl";
import { OutcomeLine } from "../common/ui/OutcomeLine";
import { PlaceSentence } from "../common/ui/PlaceSentence";
import { StateGlyph, type GlyphKey } from "../common/ui/StateGlyph";
import { Disclosure } from "./Disclosure";
import {
  folderAgreementTriedSummary,
  FOLDER_AGREEMENT_AFTER_WITHDRAW,
  FOLDER_AGREEMENT_NEEDS_A_PATH,
  FOLDER_AGREEMENT_NOTHING_TO_SETTLE,
  FOLDER_AGREEMENT_PATH,
  FOLDER_AGREEMENT_PATH_PLACEHOLDER,
  FOLDER_AGREEMENT_SAVE,
  FOLDER_AGREEMENT_SAVE_IS_RUNNING,
  FOLDER_AGREEMENT_TITLE,
  FOLDER_AGREEMENT_WITHDRAW,
  LIBRARY_PATHS_COVE,
  LIBRARY_PATHS_IN_COVE,
  LIBRARY_PATHS_NO_LONGER_IN_COVE,
  LIBRARY_PATHS_ONLY_IF_USED,
  LIBRARY_PATHS_SET_BY_YOU,
  LIBRARY_PATHS_WHISPARR,
  libraryPathName,
  ROW_CANCEL,
  ROW_CHANGE,
  ROW_CLOSE,
} from "./settingsCopy";
import {
  folderSaveOutcome,
  needOf,
  opensItsField,
  pathInForce,
  pathRemoved,
  pathSaveRefusal,
  reasonFor,
  saveSettled,
  wordsForNoPath,
  type FolderNeed,
  type FolderPress,
} from "./folderAgreementLogic";
import type { UseFolderAgreement } from "./useFolderAgreement";
import { useKeptFocus } from "./useKeptFocus";

// A tint and a mark, never a tint alone: every other status pill the product draws carries one.
const PILL_FACE: Record<FolderNeed, { variant: "amber" | "gray"; glyph: GlyphKey }> = {
  needsPath: { variant: "amber", glyph: "circleAlert" },
  needsScannedVideo: { variant: "gray", glyph: "circleDashed" },
};

const NEED_LABELS: Record<FolderNeed, string> = {
  needsPath: FOLDER_AGREEMENT_NEEDS_A_PATH,
  needsScannedVideo: FOLDER_AGREEMENT_NOTHING_TO_SETTLE,
};

/** What a folder, or how many of them, need from the reader. */
export function FolderNeedPill({
  need,
  children = NEED_LABELS[need],
}: Readonly<{ need: FolderNeed; children?: string }>) {
  const { variant, glyph } = PILL_FACE[need];
  return (
    <StatusPill variant={variant} shape="tag" icon={<StateGlyph iconKey={glyph} />}>
      {children}
    </StatusPill>
  );
}

interface FoldersProps {
  folders: UseFolderAgreement;
  /** Whether the page has a Check again control, which some sentences send the reader to. */
  checkAgainOffered: boolean;
}

interface FolderProps extends FoldersProps {
  line: FolderAgreementRootLine;
}

/** The folders as a block inside the setup card, under a title of its own. */
export function FolderPrompts({
  lines,
  ...props
}: Readonly<FoldersProps & { lines: readonly FolderAgreementRootLine[] }>) {
  return (
    <CardSection title={FOLDER_AGREEMENT_TITLE}>
      <div>
        <div className="hidden pb-2 sm:block">
          <ColumnHeads />
        </div>
        {lines.map((line) => (
          <Folder key={line.root} {...props} line={line} divided askedElsewhere={false} />
        ))}
      </div>
    </CardSection>
  );
}

/** The folders as a box inside the connection card. */
export function FolderList({
  lines,
  asked,
  ...props
}: Readonly<
  FoldersProps & {
    lines: readonly FolderAgreementRootLine[];
    /** The folders the setup card asks a path for, which take it there. */
    asked: readonly FolderAgreementRootLine[];
  }
>) {
  return (
    <div className="rounded-xl border border-border bg-card px-3 pt-3">
      <div className="hidden border-b border-border pb-2 sm:block">
        <ColumnHeads />
      </div>
      {lines.map((line, index) => (
        <Folder
          key={line.root}
          {...props}
          line={line}
          divided={index > 0}
          askedElsewhere={asked.includes(line)}
        />
      ))}
    </div>
  );
}

const COLUMNS_CLASS = "grid grid-cols-1 gap-x-6 sm:grid-cols-3";

// The height of a line of text beside its control, so a line that holds a pill is as high. The host
// stylesheet has no class for it.
export const ROW_LINE_PX = 28;

function ColumnHeads() {
  return (
    <div className={`${COLUMNS_CLASS} text-xs font-medium uppercase tracking-wide text-muted`}>
      <span>{LIBRARY_PATHS_IN_COVE}</span>
      <span className="sm:col-span-2">{FOLDER_AGREEMENT_PATH}</span>
    </div>
  );
}

/** Which path a line is, where the page is too narrow for two columns and their heads. */
function Side({ children }: Readonly<{ children: string }>) {
  return <span className={`w-16 shrink-0 sm:hidden ${HELPER_CLASS}`}>{children}</span>;
}

function Folder({
  divided,
  askedElsewhere,
  ...props
}: Readonly<FolderProps & { divided: boolean; askedElsewhere: boolean }>) {
  const { line } = props;
  const answerId = useId();
  const answer = <SaveAnswer {...props} id={answerId} />;
  return (
    <div
      data-root={line.root}
      className={`${COLUMNS_CLASS} items-start gap-y-0.5 py-3 ${divided ? "border-t border-border" : ""}`}
    >
      <CovePath line={line} />
      <div className="min-w-0 sm:col-span-2">
        {needOf(line) === null ? (
          <>
            <SettledFolder {...props} answerId={answerId} />
            {answer}
          </>
        ) : (
          <div className="space-y-2">
            {askedElsewhere ? (
              <WhisparrPath {...props} />
            ) : (
              <>
                <Outstanding {...props} answerId={answerId} />
                {answer}
              </>
            )}
          </div>
        )}
      </div>
    </div>
  );
}

function CovePath({ line }: Readonly<{ line: FolderAgreementRootLine }>) {
  return (
    <div className="flex min-w-0 items-baseline">
      <Side>{LIBRARY_PATHS_COVE}</Side>
      <div className="min-w-0">
        <h4 className={`break-words py-1 ${VALUE_MONO_CLASS}`}>{line.root}</h4>
        {line.state === "noLongerALibraryPath" ? (
          <p className={`pb-1 ${HELPER_CLASS}`}>{LIBRARY_PATHS_NO_LONGER_IN_COVE}</p>
        ) : null}
      </div>
    </div>
  );
}

function WhisparrPath({ line, checkAgainOffered }: Readonly<FolderProps>) {
  const path = pathInForce(line);
  const words = path === null ? wordsForNoPath(line, checkAgainOffered) : null;
  const need = needOf(line);
  return (
    <div className="flex min-w-0 items-baseline">
      <Side>{LIBRARY_PATHS_WHISPARR}</Side>
      <div
        className="flex min-w-0 flex-wrap items-center gap-x-3 gap-y-1"
        style={{ minHeight: ROW_LINE_PX }}
      >
        {path === null ? null : (
          <p className="min-w-0 break-words py-1 font-mono text-sm text-secondary">{path}</p>
        )}
        {words === null ? null : <p className="min-w-0 py-1 text-sm text-secondary">{words}</p>}
        {line.mapping === null ? null : (
          <span className={HELPER_CLASS}>{LIBRARY_PATHS_SET_BY_YOU}</span>
        )}
        {need === null ? null : <FolderNeedPill need={need} />}
      </div>
    </div>
  );
}

interface WithAnswer {
  /** The id of what the last save came to, which describes the field. */
  answerId: string;
}

const ROW_ACTION_CLASS = "shrink-0 py-1 text-sm text-accent hover:underline";

/** Whether a path other than the one in force is typed under the folder. */
function isEdited({ folders, line }: FolderProps): boolean {
  const draft = folders.drafts[line.root];
  return draft !== undefined && draft !== (pathInForce(line) ?? "");
}

/** A folder nothing is needed for, with what can be done to its path at the end of the line. */
function SettledFolder(props: Readonly<FolderProps & WithAnswer>) {
  const { folders, line } = props;
  const { root } = line;
  const opens = opensItsField(line);
  const open = opens && folders.isOpen(root);
  let action = ROW_CHANGE;
  if (open) action = isEdited(props) ? ROW_CANCEL : ROW_CLOSE;

  // Only a press moves the focus into the field. A field that comes back open leaves it alone.
  const form = useRef<HTMLDivElement>(null);
  const pressed = useRef(false);
  useEffect(() => {
    if (pressed.current) form.current?.querySelector<HTMLInputElement>("input:enabled")?.focus();
    pressed.current = false;
  }, [open]);

  return (
    <>
      <div className="flex min-w-0 items-start justify-between gap-3">
        <WhisparrPath {...props} />
        {opens ? (
          <button
            type="button"
            aria-label={`${action} ${libraryPathName(root)}`}
            aria-expanded={open}
            className={ROW_ACTION_CLASS}
            onClick={() => {
              if (open) {
                folders.close(root);
              } else {
                pressed.current = true;
                folders.open(root);
              }
            }}
          >
            {action}
          </button>
        ) : null}
        {line.state === "noLongerALibraryPath" ? (
          <Withdraw folders={folders} root={root} className={ROW_ACTION_CLASS} />
        ) : null}
      </div>
      {open ? (
        <div ref={form} className="pt-2">
          <PathField {...props} />
        </div>
      ) : null}
    </>
  );
}

/** Why a folder needs something, and the control that gives it. */
function Outstanding(props: Readonly<FolderProps & WithAnswer>) {
  const { folders, line, checkAgainOffered } = props;
  const { root, mapping, pathsTried, state } = line;
  const reason = reasonFor(line, checkAgainOffered);
  const field = useRef<HTMLDivElement>(null);
  return (
    <>
      <div className="flex min-w-0 items-start justify-between gap-3">
        <WhisparrPath {...props} />
        {mapping !== null && state === "needsPath" && isEdited(props) ? (
          <button
            type="button"
            aria-label={`${ROW_CANCEL} ${libraryPathName(root)}`}
            className={ROW_ACTION_CLASS}
            onClick={() => {
              folders.close(root);
              // This control goes away. While a save runs the field is off, so Save takes the focus.
              field.current?.querySelector<HTMLElement>("input:enabled, button")?.focus();
            }}
          >
            {ROW_CANCEL}
          </button>
        ) : null}
      </div>

      {reason === null ? null : (
        <p className={HELPER_CLASS}>
          <PlaceSentence sentence={reason} coveLinks />
        </p>
      )}

      {/* The path tried for a stated one is the path itself, which the reason names. */}
      {pathsTried.length === 0 || mapping !== null ? null : (
        <Disclosure summary={folderAgreementTriedSummary(pathsTried.length)}>
          <ul className={`list-none space-y-0.5 font-mono ${HELPER_CLASS}`}>
            {pathsTried.map((path) => (
              <li key={path} className="break-all">
                {path}
              </li>
            ))}
          </ul>
        </Disclosure>
      )}

      {state === "needsPath" ? (
        <div ref={field}>
          <PathField {...props} />
        </div>
      ) : null}
      {state === "needsScannedVideo" && mapping !== null ? (
        <Withdraw folders={folders} root={root} />
      ) : null}
    </>
  );
}

/** Takes back the path a reader entered. Drawn as a button, or as `className` says. */
function Withdraw({
  folders,
  root,
  className,
}: Readonly<{ folders: UseFolderAgreement; root: string; className?: string }>) {
  return (
    <DisabledControl
      name={FOLDER_AGREEMENT_WITHDRAW}
      nameSuffix={root}
      variant={className === undefined ? "ghost" : "plain"}
      className={className}
      reason={folders.press.kind === "inFlight" ? FOLDER_AGREEMENT_SAVE_IS_RUNNING : null}
      onClick={() => {
        folders.withdraw(root);
      }}
    />
  );
}

function PathField({
  folders,
  line,
  answerId,
}: Readonly<{
  folders: UseFolderAgreement;
  line: FolderAgreementRootLine;
  /** The id of what the last save came to, which describes the field. */
  answerId: string;
}>) {
  const { root, mapping, state } = line;
  const { press } = folders;
  const path = folders.drafts[root] ?? pathInForce(line) ?? "";
  // One save runs at a time, so another folder's save holds this one too.
  const running = press.kind === "inFlight" ? FOLDER_AGREEMENT_SAVE_IS_RUNNING : null;
  return (
    <div>
      {/* The column's head or the line's own word names the field, so it draws no label. */}
      <Field
        label=""
        helper={state === "notFoundInWhisparr" ? LIBRARY_PATHS_ONLY_IF_USED : undefined}
      >
        {(id, describedBy) => (
          <div className="flex flex-wrap items-center gap-3">
            <div className="min-w-0 flex-1">
              <input
                id={id}
                type="text"
                placeholder={FOLDER_AGREEMENT_PATH_PLACEHOLDER}
                aria-label={`${FOLDER_AGREEMENT_PATH}: ${root}`}
                aria-describedby={
                  describedBy === undefined ? answerId : `${describedBy} ${answerId}`
                }
                value={path}
                disabled={running !== null}
                onChange={(e) => {
                  folders.editPath(root, e.target.value);
                }}
                className={`${INPUT_CLASS} font-mono`}
              />
            </div>
            <DisabledControl
              name={FOLDER_AGREEMENT_SAVE}
              nameSuffix={root}
              variant="ghost"
              reason={running ?? pathSaveRefusal(line, path)}
              busy={press.kind === "inFlight" && press.sent.body.coveRoot === root}
              onClick={() => {
                folders.save(root, path);
              }}
            />
          </div>
        )}
      </Field>
      {mapping !== null && path === mapping ? (
        <p className={`mt-1 flex flex-wrap items-center gap-x-2 ${HELPER_CLASS}`}>
          <Withdraw
            folders={folders}
            root={root}
            className="shrink-0 py-1 text-xs text-accent hover:underline"
          />
          {FOLDER_AGREEMENT_AFTER_WITHDRAW}
        </p>
      ) : null}
    </div>
  );
}

function SaveAnswer({
  folders,
  line,
  ...props
}: Readonly<{
  id: string;
  folders: UseFolderAgreement;
  line: FolderAgreementRootLine;
  checkAgainOffered: boolean;
}>) {
  const answer = folders.answers[line.root];
  // Remove this path goes away with the set path, and Save once the folder needs nothing and its
  // field is closed.
  const gone = pathRemoved(answer)
    ? line.mapping === null
    : needOf(line) === null && !folders.isOpen(line.root);
  return <AnswerLine {...props} answer={answer} gone={gone} />;
}

/** The answer to a removal that took the folder's own row away with its path. */
export function RemovedRowAnswer({
  folders,
  lines,
}: Readonly<{ folders: UseFolderAgreement; lines: readonly FolderAgreementRootLine[] }>) {
  const root = Object.keys(folders.answers).findLast(
    (answered) =>
      pathRemoved(folders.answers[answered]) && !lines.some((line) => line.root === answered),
  );
  // Keyed by the folder, so a second removal takes the focus as the first did.
  return root === undefined ? null : (
    <AnswerLine key={root} answer={folders.answers[root]} gone checkAgainOffered={false} />
  );
}

function AnswerLine({
  id,
  answer,
  gone,
  checkAgainOffered,
}: Readonly<{
  id?: string;
  answer: FolderPress | undefined;
  /** Whether the control that was pressed goes away once the save has settled the folder. */
  gone: boolean;
  checkAgainOffered: boolean;
}>) {
  const settled = saveSettled(answer);
  const place = useKeptFocus(settled && gone, settled);
  const said = answer === undefined ? null : folderSaveOutcome(answer, checkAgainOffered);
  return (
    <div id={id} ref={place} tabIndex={-1} className="outline-none">
      <OutcomeLine
        kind={said?.kind ?? "muted"}
        sentence={said?.sentence ?? null}
        className={said === null ? undefined : "pt-2"}
        coveLinks
      />
    </div>
  );
}
