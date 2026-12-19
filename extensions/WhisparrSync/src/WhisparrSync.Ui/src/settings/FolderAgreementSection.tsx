/**
 * One row per Cove library folder, pairing the folder with the path Whisparr reaches it at. The
 * status card draws the rows that need a path while a root folder check asks for one, and a row of
 * the options card draws the rest.
 *
 * A settled row keeps its path field closed, because the pair on its header line is the whole of
 * what it has to say. Change opens the field holding the path in force, so saving it unedited keeps
 * that path, and saving it blank withdraws it. Where no typed path can be stored, the field is
 * replaced by a withdraw control.
 */
import {
  Button,
  CardSection,
  CollapsibleSection,
  Field,
  HELPER_CLASS,
  INPUT_CLASS,
  Spinner,
  StatusPill,
  StatusText,
  VALUE_MONO_CLASS,
} from "@cove-extensions/ui-shared";
import { useEffect, useId, useRef, useState } from "react";

import type { FolderAgreementRootLine } from "../wire";
import { AsyncRegion } from "../common/ui/AsyncRegion";
import { DisabledControl } from "../common/ui/DisabledControl";
import { OutcomeLine } from "../common/ui/OutcomeLine";
import { PlaceSentence } from "../common/ui/PlaceSentence";
import { RefusalNotice } from "../common/ui/RefusalNotice";
import { StateGlyph, type GlyphKey } from "../common/ui/StateGlyph";
import { deriveAsyncRegionState } from "../common/ui/asyncRegionLogic";
import { READ_IS_STALE, TRY_AGAIN } from "../common/ui/copy";
import { DISCLOSURE_SUMMARY_CLASS } from "../common/ui/textRoles";
import {
  folderAgreementCountSummary,
  folderAgreementTriedSummary,
  FOLDER_AGREEMENT_CANCEL,
  FOLDER_AGREEMENT_CHANGE,
  FOLDER_AGREEMENT_DESCRIPTION,
  FOLDER_AGREEMENT_PATH,
  FOLDER_AGREEMENT_PATH_HELPER,
  FOLDER_AGREEMENT_SAVE,
  FOLDER_AGREEMENT_SAVE_IS_RUNNING,
  FOLDER_AGREEMENT_READING,
  FOLDER_AGREEMENT_TITLE,
  FOLDER_AGREEMENT_UNREADABLE,
  FOLDER_AGREEMENT_WITHDRAW,
} from "./settingsCopy";
import {
  asksForAPath,
  reasonFor,
  saveAnswerSentence,
  saveSettled,
  STATE_LABELS,
  stateOf,
  withdrawsOnly,
  type FolderAgreementState,
  type FolderSaveAnswer,
} from "./folderAgreementLogic";
import type { UseFolderAgreement } from "./useFolderAgreement";

// A tint and a mark, never a tint alone: every other status pill the product draws carries one.
const PILL_FACE: Record<
  FolderAgreementState,
  { variant: "green" | "amber" | "gray"; glyph: GlyphKey }
> = {
  settled: { variant: "green", glyph: "check" },
  needsAPath: { variant: "amber", glyph: "circleAlert" },
  nothingToSettle: { variant: "gray", glyph: "circleDashed" },
};

export interface FolderPromptsProps {
  folders: UseFolderAgreement;
  lines: readonly FolderAgreementRootLine[];
}

/** The rows as a block inside the status card, under the section's own title. */
export function FolderPrompts(props: Readonly<FolderPromptsProps>) {
  return (
    <CardSection title={FOLDER_AGREEMENT_TITLE}>
      <Prompts {...props} />
    </CardSection>
  );
}

export function FolderAgreementSection({ folders, lines }: Readonly<FolderPromptsProps>) {
  const { read } = folders;
  return (
    <AsyncRegion
      // A failed read must still draw something. Drawing nothing reads as no folders outstanding.
      // With rows held, the ones not listed here are in the status card.
      available={lines.length > 0 || (!read.hasContent && (read.failed || read.reading))}
      state={deriveAsyncRegionState(read)}
      reading={
        <div className="flex items-center gap-3 px-4 py-3">
          <Spinner />
          <StatusText kind="muted">{FOLDER_AGREEMENT_READING}</StatusText>
        </div>
      }
      empty={null}
      outageNotice={<RefusalNotice reason={READ_IS_STALE} />}
      failed={
        <CollapsibleSection key="failed" title={FOLDER_AGREEMENT_TITLE} defaultOpen>
          <div className="flex flex-wrap items-center gap-3">
            <p role="alert">
              <StatusText kind="error" size="sm">
                {FOLDER_AGREEMENT_UNREADABLE}
              </StatusText>
            </p>
            <Button variant="ghost" onClick={folders.reread}>
              {TRY_AGAIN}
            </Button>
          </div>
        </CollapsibleSection>
      }
      content={
        <CollapsibleSection
          key="content"
          title={FOLDER_AGREEMENT_TITLE}
          summary={folderAgreementCountSummary(lines.length)}
          defaultOpen={lines.some((line) => stateOf(line) === "needsAPath")}
        >
          <p className="text-sm text-secondary">{FOLDER_AGREEMENT_DESCRIPTION}</p>
          <Prompts folders={folders} lines={lines} />
        </CollapsibleSection>
      }
    />
  );
}

function Prompts({ folders, lines }: Readonly<FolderPromptsProps>) {
  const { drafts, saving, answers } = folders;
  return (
    <ul className="list-none space-y-2">
      {lines.map((line) => (
        <Prompt
          key={line.root}
          line={line}
          draft={drafts[line.root] ?? ""}
          saving={saving === line.root}
          blocked={saving !== null && saving !== line.root}
          answer={answers[line.root] ?? null}
          onPathChange={folders.editPath}
          onSave={folders.save}
          onWithdraw={folders.withdraw}
        />
      ))}
    </ul>
  );
}

function Prompt({
  line,
  draft,
  saving,
  blocked,
  answer,
  onPathChange,
  onSave,
  onWithdraw,
}: Readonly<{
  line: FolderAgreementRootLine;
  draft: string;
  saving: boolean;
  /** Another folder's save is in flight, so this one would be refused. */
  blocked: boolean;
  answer: FolderSaveAnswer | null;
  onPathChange: (root: string, next: string) => void;
  onSave: (root: string) => void;
  onWithdraw: (root: string) => void;
}>) {
  const [opened, setOpened] = useState(false);
  const pathField = useRef<HTMLInputElement>(null);
  const answerId = useId();
  // Change opens the field so the path can be typed, so the field takes the focus it opens with.
  useEffect(() => {
    if (opened) pathField.current?.focus();
  }, [opened]);
  const state = stateOf(line);
  const reason = reasonFor(line);
  const blockedReason = saving || blocked ? FOLDER_AGREEMENT_SAVE_IS_RUNNING : null;
  // A settled folder asks for nothing, so its field stays closed until the reader opens it.
  const fieldShown = asksForAPath(line) && (state !== "settled" || opened);

  return (
    <li
      data-root={line.root}
      className="space-y-2 rounded-xl border border-border bg-card px-3 py-2"
    >
      <div className="flex flex-wrap items-center gap-2">
        <StatusPill
          variant={PILL_FACE[state].variant}
          shape="tag"
          icon={<StateGlyph iconKey={PILL_FACE[state].glyph} />}
        >
          {STATE_LABELS[state]}
        </StatusPill>
        {/* One unit, so a narrow row wraps the pair under the pill rather than between its halves. */}
        <span className="inline-flex min-w-0 flex-wrap items-center gap-2">
          <span className={VALUE_MONO_CLASS}>{line.root}</span>
          {line.mapping === null ? null : (
            <>
              <span className="text-muted">→</span>
              <span className={VALUE_MONO_CLASS}>{line.mapping}</span>
            </>
          )}
        </span>
        {state === "settled" ? (
          <button
            type="button"
            aria-label={`${opened ? FOLDER_AGREEMENT_CANCEL : FOLDER_AGREEMENT_CHANGE} ${line.root}`}
            aria-expanded={opened}
            className="ml-auto rounded px-2 py-0.5 text-xs text-secondary hover:text-foreground"
            onClick={() => {
              if (!opened) onPathChange(line.root, line.mapping ?? "");
              setOpened(!opened);
            }}
          >
            {opened ? FOLDER_AGREEMENT_CANCEL : FOLDER_AGREEMENT_CHANGE}
          </button>
        ) : null}
      </div>

      {reason === null ? null : (
        <p className={HELPER_CLASS}>
          <PlaceSentence sentence={reason} />
        </p>
      )}

      {line.pathsTried.length === 0 ? null : (
        <details>
          <summary className={DISCLOSURE_SUMMARY_CLASS}>
            {folderAgreementTriedSummary(line.pathsTried.length)}
          </summary>
          <ul className={`mt-1 list-none space-y-0.5 font-mono ${HELPER_CLASS}`}>
            {line.pathsTried.map((path) => (
              <li key={path}>{path}</li>
            ))}
          </ul>
        </details>
      )}

      {/* What can be done about the folder is a different subject from what is outstanding on it,
          so a hairline closes the lines above rather than spacing alone. */}
      {fieldShown ? (
        <div className="border-t border-border pt-2">
          <Field
            label={FOLDER_AGREEMENT_PATH}
            helper={line.mapping === null ? undefined : FOLDER_AGREEMENT_PATH_HELPER}
          >
            {(id, describedBy) => (
              <div className="flex flex-wrap items-center gap-2">
                <input
                  ref={pathField}
                  id={id}
                  type="text"
                  aria-label={`${FOLDER_AGREEMENT_PATH}: ${line.root}`}
                  aria-describedby={
                    describedBy === undefined ? answerId : `${describedBy} ${answerId}`
                  }
                  value={draft}
                  disabled={blockedReason !== null}
                  onChange={(e) => {
                    onPathChange(line.root, e.target.value);
                  }}
                  className={`${INPUT_CLASS} flex-1 font-mono`}
                />
                <DisabledControl
                  name={FOLDER_AGREEMENT_SAVE}
                  nameSuffix={line.root}
                  variant="ghost"
                  reason={blockedReason}
                  busy={saving}
                  onClick={() => {
                    onSave(line.root);
                  }}
                />
              </div>
            )}
          </Field>
        </div>
      ) : null}

      {withdrawsOnly(line) ? (
        <div className="border-t border-border pt-2">
          <DisabledControl
            name={FOLDER_AGREEMENT_WITHDRAW}
            nameSuffix={line.root}
            variant="ghost"
            reason={blockedReason}
            onClick={() => {
              onWithdraw(line.root);
            }}
          />
        </div>
      ) : null}

      <div id={answerId}>
        <OutcomeLine
          kind={answer !== null && saveSettled(answer) ? "success" : "error"}
          sentence={answer === null ? null : saveAnswerSentence(answer)}
        />
      </div>
    </li>
  );
}
