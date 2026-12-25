/**
 * The Cove library folders, each with the path Whisparr reaches it at. The setup card draws the
 * ones that need a path while a root folder check asks for one, and the connection card the rest.
 *
 * A settled folder is a row that opens its path field. A folder with something outstanding shows
 * why and what can be done about it at once. Saving a path blank withdraws it. Where no typed path
 * can be stored, the field is replaced by a withdraw control.
 */
import {
  Button,
  CardSection,
  Field,
  HELPER_CLASS,
  INPUT_CLASS,
  Spinner,
  StatusPill,
  StatusText,
  SUBTITLE_CLASS,
  VALUE_MONO_CLASS,
} from "@cove-extensions/ui-shared";
import { useId } from "react";

import type { FolderAgreementRootLine } from "../wire";
import { AsyncRegion } from "../common/ui/AsyncRegion";
import { DisabledControl } from "../common/ui/DisabledControl";
import { OutcomeLine } from "../common/ui/OutcomeLine";
import { PlaceSentence } from "../common/ui/PlaceSentence";
import { RefusalNotice } from "../common/ui/RefusalNotice";
import { StateGlyph, type GlyphKey } from "../common/ui/StateGlyph";
import { deriveAsyncRegionState } from "../common/ui/asyncRegionLogic";
import { READ_IS_STALE, TRY_AGAIN } from "../common/ui/copy";
import { ConnectionRow } from "./ConnectionRow";
import { Disclosure } from "./Disclosure";
import {
  folderAgreementTriedSummary,
  folderRowTitle,
  folderRowValue,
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
} from "./folderAgreementLogic";
import type { UseFolderAgreement } from "./useFolderAgreement";

type OutstandingState = Exclude<FolderAgreementState, "settled">;

// A tint and a mark, never a tint alone: every other status pill the product draws carries one.
const PILL_FACE: Record<OutstandingState, { variant: "amber" | "gray"; glyph: GlyphKey }> = {
  needsAPath: { variant: "amber", glyph: "circleAlert" },
  nothingToSettle: { variant: "gray", glyph: "circleDashed" },
};

interface FoldersProps {
  folders: UseFolderAgreement;
  lines: readonly FolderAgreementRootLine[];
}

interface FolderProps {
  folders: UseFolderAgreement;
  line: FolderAgreementRootLine;
}

/** The folders as a block inside the setup card, under a title of its own. */
export function FolderPrompts({ folders, lines }: Readonly<FoldersProps>) {
  return (
    <CardSection title={FOLDER_AGREEMENT_TITLE}>
      <Folders folders={folders} lines={lines} />
    </CardSection>
  );
}

/** The folders as rows of the connection card. */
export function FolderRows({ folders, lines }: Readonly<FoldersProps>) {
  const { read } = folders;
  return (
    <AsyncRegion
      // A failed read must still draw something. Drawing nothing reads as no folders outstanding.
      // With folders held, the ones not listed here are in the setup card.
      available={lines.length > 0 || (!read.hasContent && (read.failed || read.reading))}
      state={deriveAsyncRegionState(read)}
      reading={
        <div className="flex items-center gap-3 border-t border-border py-3">
          <Spinner />
          <StatusText kind="muted">{FOLDER_AGREEMENT_READING}</StatusText>
        </div>
      }
      empty={null}
      outageNotice={
        <div className="border-t border-border py-3">
          <RefusalNotice reason={READ_IS_STALE} />
        </div>
      }
      failed={
        <div className="flex flex-wrap items-center gap-3 border-t border-border py-3">
          <p role="alert">
            <StatusText kind="error" size="sm">
              {FOLDER_AGREEMENT_UNREADABLE}
            </StatusText>
          </p>
          <Button variant="ghost" onClick={folders.reread}>
            {TRY_AGAIN}
          </Button>
        </div>
      }
      content={<Folders folders={folders} lines={lines} />}
    />
  );
}

function Folders({ folders, lines }: Readonly<FoldersProps>) {
  return (
    <div>
      {lines.map((line) => {
        const state = stateOf(line);
        return (
          <div key={line.root} data-root={line.root}>
            {state === "settled" ? (
              <SettledFolder folders={folders} line={line} />
            ) : (
              <OutstandingFolder folders={folders} line={line} state={state} />
            )}
          </div>
        );
      })}
    </div>
  );
}

function SettledFolder({ folders, line }: Readonly<FolderProps>) {
  const { root, mapping } = line;
  const draft = folders.drafts[root];
  const answerId = useId();
  return (
    <ConnectionRow
      name={folderRowTitle(root)}
      value={mapping === null ? "" : folderRowValue(mapping)}
      edited={draft !== undefined && draft !== mapping}
      onDiscard={() => {
        folders.discard(root);
      }}
      outcome={<SaveAnswer id={answerId} folders={folders} root={root} />}
    >
      <PathField folders={folders} line={line} answerId={answerId} />
    </ConnectionRow>
  );
}

function OutstandingFolder({
  folders,
  line,
  state,
}: Readonly<FolderProps & { state: OutstandingState }>) {
  const { root, mapping, pathsTried } = line;
  const reason = reasonFor(line);
  const answerId = useId();
  return (
    <div className="space-y-2 border-t border-border py-3">
      <div className="flex flex-wrap items-center gap-2">
        <h4 className={`min-w-0 break-all ${SUBTITLE_CLASS}`}>{folderRowTitle(root)}</h4>
        <StatusPill
          variant={PILL_FACE[state].variant}
          shape="tag"
          icon={<StateGlyph iconKey={PILL_FACE[state].glyph} />}
        >
          {STATE_LABELS[state]}
        </StatusPill>
        {mapping === null ? null : (
          <span className={`min-w-0 break-words ${VALUE_MONO_CLASS}`}>
            {folderRowValue(mapping)}
          </span>
        )}
      </div>

      {reason === null ? null : (
        <p className={HELPER_CLASS}>
          <PlaceSentence sentence={reason} />
        </p>
      )}

      {pathsTried.length === 0 ? null : (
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

      {asksForAPath(line) ? <PathField folders={folders} line={line} answerId={answerId} /> : null}

      {withdrawsOnly(line) ? (
        <DisabledControl
          name={FOLDER_AGREEMENT_WITHDRAW}
          nameSuffix={root}
          variant="ghost"
          reason={folders.saving === null ? null : FOLDER_AGREEMENT_SAVE_IS_RUNNING}
          onClick={() => {
            folders.withdraw(root);
          }}
        />
      ) : null}

      <SaveAnswer id={answerId} folders={folders} root={root} />
    </div>
  );
}

function PathField({
  folders,
  line,
  answerId,
}: Readonly<
  FolderProps & {
    /** The id of what the last save came to, which describes the field. */
    answerId: string;
  }
>) {
  const { root, mapping } = line;
  const path = folders.drafts[root] ?? mapping ?? "";
  // One save runs at a time, so another folder's save holds this one too.
  const blockedReason = folders.saving === null ? null : FOLDER_AGREEMENT_SAVE_IS_RUNNING;
  return (
    <Field
      label={FOLDER_AGREEMENT_PATH}
      helper={mapping === null ? undefined : FOLDER_AGREEMENT_PATH_HELPER}
    >
      {(id, describedBy) => (
        <div className="flex flex-wrap items-center gap-3">
          <div className="min-w-0 flex-1">
            <input
              id={id}
              type="text"
              aria-label={`${FOLDER_AGREEMENT_PATH}: ${root}`}
              aria-describedby={describedBy === undefined ? answerId : `${describedBy} ${answerId}`}
              value={path}
              disabled={blockedReason !== null}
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
            reason={blockedReason}
            busy={folders.saving === root}
            onClick={() => {
              folders.save(root, path);
            }}
          />
        </div>
      )}
    </Field>
  );
}

function SaveAnswer({
  id,
  folders,
  root,
}: Readonly<{ id: string; folders: UseFolderAgreement; root: string }>) {
  const answer = folders.answers[root];
  return (
    <div id={id}>
      <OutcomeLine
        kind={answer !== undefined && saveSettled(answer) ? "success" : "error"}
        sentence={answer === undefined ? null : saveAnswerSentence(answer)}
        className={answer === undefined ? undefined : "pt-2"}
      />
    </div>
  );
}
