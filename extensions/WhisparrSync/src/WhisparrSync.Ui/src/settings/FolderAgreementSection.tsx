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
  CardSection,
  CollapsibleSection,
  Field,
  INPUT_CLASS,
  Spinner,
  StatusPill,
  StatusText,
} from "@cove-extensions/ui-shared";
import { useState } from "react";

import type { FolderAgreementRootLine } from "../wire";
import { AsyncRegion } from "../common/ui/AsyncRegion";
import { DisabledControl } from "../common/ui/DisabledControl";
import { StateGlyph, type GlyphKey } from "../common/ui/StateGlyph";
import { deriveAsyncRegionState } from "../common/ui/asyncRegionLogic";
import {
  folderAgreementCountSummary,
  folderAgreementTriedSummary,
  FOLDER_AGREEMENT_CANCEL,
  FOLDER_AGREEMENT_CHANGE,
  FOLDER_AGREEMENT_DESCRIPTION,
  FOLDER_AGREEMENT_FOUND_BY_COVE,
  FOLDER_AGREEMENT_NO_PATH_YET,
  FOLDER_AGREEMENT_PATH,
  FOLDER_AGREEMENT_PATH_HELPER,
  FOLDER_AGREEMENT_SAVE,
  FOLDER_AGREEMENT_SAVE_IS_RUNNING,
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
  return (
    <AsyncRegion
      // A failed read must still draw something. Drawing nothing reads as no folders outstanding.
      // With rows held, the ones not listed here are in the status card.
      available={lines.length > 0 || (folders.read.failed && !folders.read.hasContent)}
      state={deriveAsyncRegionState(folders.read)}
      reading={null}
      empty={null}
      failed={
        <CollapsibleSection title={FOLDER_AGREEMENT_TITLE} defaultOpen>
          <StatusText kind="error">{FOLDER_AGREEMENT_UNREADABLE}</StatusText>
        </CollapsibleSection>
      }
      content={
        <CollapsibleSection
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
          <span className="font-mono text-sm text-primary">{line.root}</span>
          <span className="text-muted">→</span>
          {line.mapping === null ? (
            <span className="text-sm text-muted">
              {state === "settled" ? FOLDER_AGREEMENT_FOUND_BY_COVE : FOLDER_AGREEMENT_NO_PATH_YET}
            </span>
          ) : (
            <span className="font-mono text-sm text-primary">{line.mapping}</span>
          )}
        </span>
        {state === "settled" ? (
          <button
            type="button"
            aria-label={`${opened ? FOLDER_AGREEMENT_CANCEL : FOLDER_AGREEMENT_CHANGE} ${line.root}`}
            className="ml-auto rounded px-2 py-0.5 text-xs text-secondary hover:text-primary"
            onClick={() => {
              if (!opened) onPathChange(line.root, line.mapping ?? "");
              setOpened(!opened);
            }}
          >
            {opened ? FOLDER_AGREEMENT_CANCEL : FOLDER_AGREEMENT_CHANGE}
          </button>
        ) : null}
      </div>

      {reason === null ? null : <p className="text-xs text-secondary">{reason}</p>}

      {line.pathsTried.length === 0 ? null : (
        <details className="text-xs text-muted">
          <summary className="cursor-pointer">
            {folderAgreementTriedSummary(line.pathsTried.length)}
          </summary>
          <ul className="mt-1 list-none space-y-0.5 font-mono">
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
                  id={id}
                  type="text"
                  aria-label={`${FOLDER_AGREEMENT_PATH}: ${line.root}`}
                  aria-describedby={describedBy}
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
                  onClick={() => {
                    onSave(line.root);
                  }}
                />
                {saving ? <Spinner /> : null}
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

      {answer === null ? null : (
        <StatusText kind={saveSettled(answer) ? "success" : "error"}>
          {saveAnswerSentence(answer)}
        </StatusText>
      )}
    </li>
  );
}
