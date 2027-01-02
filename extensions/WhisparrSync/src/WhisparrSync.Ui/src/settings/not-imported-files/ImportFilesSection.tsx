/** The files that Whisparr downloaded and Cove did not import, by what the user has to do. */
import { useId, useState, type ReactNode } from "react";

import type { ImportBannerView, ImportRetryRequest } from "../../wire";
import { useSetup } from "../../common/lib/useSetup";
import { TRY_AGAIN, WAITING_FOR_WHISPARR } from "../../common/ui/copy";
import { DisabledControl } from "../../common/ui/DisabledControl";
import { Mark } from "../../common/ui/MarkedLine";
import { NOTICE_TITLE_CLASS } from "../../common/ui/NoticeBox";
import { PlaceSentence } from "../../common/ui/PlaceSentence";
import { PortaledConfirm } from "../../common/ui/PortaledConfirm";
import { RefusalNotice } from "../../common/ui/RefusalNotice";
import { hasFailed, requestFailure } from "../changeFailure";
import { ProblemLine } from "../ProblemLine";
import { useKeptFocus } from "../useKeptFocus";
import { filesWaiting } from "../waiting/amount";
import { LIST_INTERVAL_MS } from "../waiting/listInterval";
import { howManyWait } from "../waiting/waitingCopy";
import { WaitingList } from "../waiting/WaitingList";
import { announcedOf, importCards, noWhisparrHeading, type ImportFileRow } from "./importCards";
import {
  fileNameIn,
  IMPORT_CANNOT_TRY_AGAIN,
  IMPORT_DISMISS,
  IMPORT_DISMISS_CONFIRM,
  IMPORT_FIX_THEN_TRY_AGAIN,
  IMPORT_IMPORTED,
  IMPORT_IS_BEING_CLEARED,
  IMPORT_NOT_TRIED,
  IMPORT_SCAN_TITLE,
  IMPORT_SOME_FILES,
  IMPORT_THESE_FILES,
  IMPORT_TRYING_AGAIN,
  importFilesNotListed,
} from "./importCopy";
import type { ImportFiles } from "./useImportFiles";

const ROW_BUTTON_CLASS = "w-full shrink-0 justify-center sm:w-auto";
const ANYWHERE = { overflowWrap: "anywhere" } as const;

export function ImportFilesSection({
  id,
  files,
  whisparrBase,
}: Readonly<{ id: string; files: ImportFiles; whisparrBase: string }>) {
  // The list that the user saw on the press. It can be read again while the question is open.
  const [confirming, setConfirming] = useState<ImportBannerView>();
  const { rows, listed, hasUnlistedFiles, dismissPress, answered } = files;
  const amount = filesWaiting({ files: listed, hasUnlistedFiles });
  const listedRows = rows.filter((row) => row.state.kind === "listed");
  const canRetry = listedRows.some((row) => row.canRetry);
  const dismissing = dismissPress.kind === "inFlight";
  const dismissFailure = hasFailed(dismissPress) ? requestFailure(dismissPress) : null;
  const inFlight = files.retrying === null ? null : WAITING_FOR_WHISPARR;
  const unavailable = dismissing ? IMPORT_IS_BEING_CLEARED : inFlight;
  // The page has no control that checks Whisparr again after the user changed it.
  const setup = useSetup(true, "always", (state) =>
    noWhisparrHeading(state) === null ? false : LIST_INTERVAL_MS,
  ).state;
  const noWhisparr = noWhisparrHeading(setup);
  const setupReason = noWhisparr === null ? null : setup.sentence;
  const hasCards = rows.length > 0 || hasUnlistedFiles;
  const latest = rows.find(({ path }) => path === answered);

  return (
    <WaitingList
      id={id}
      title={listed === 0 && hasUnlistedFiles ? IMPORT_SOME_FILES : IMPORT_THESE_FILES}
      count={amount.count === 0 ? null : howManyWait(amount)}
      hint={
        (canRetry || (setupReason !== null && listedRows.length > 0)) && (
          <div className="mt-1 text-sm text-secondary">
            {setupReason === null ? (
              <NamingControl sentence={IMPORT_FIX_THEN_TRY_AGAIN} control={TRY_AGAIN} />
            ) : (
              <RefusalNotice reason={setupReason} />
            )}
          </div>
        )
      }
      isPending={files.isPending}
      notRead={files.notRead}
      hasRows={hasCards}
      onReadAgain={files.readAgain}
      end={
        amount.count > 0 && (
          <div className="flex flex-col gap-x-4 gap-y-2 sm:flex-row sm:items-center sm:justify-end">
            {dismissFailure !== null && (
              <ProblemLine
                sentence={dismissFailure}
                size="xs"
                whisparrBase={whisparrBase}
                className=""
              />
            )}
            <DisabledControl
              name={IMPORT_DISMISS}
              variant="ghost"
              className={ROW_BUTTON_CLASS}
              reason={unavailable}
              busy={dismissing}
              onClick={() => {
                setConfirming(files.read);
              }}
            />
          </div>
        )
      }
    >
      {/* One for the whole list, because an answer can move its row to another card. */}
      <p role="status" aria-live="polite" className="sr-only">
        {dismissFailure ?? (latest === undefined ? "" : announcedOf(latest))}
      </p>
      {hasCards && (
        <ul className="list-none space-y-4">
          {importCards(rows, noWhisparr).map((card) => {
            const open = card.rows.filter(({ state }) => state.kind === "listed");
            const isOpen = open.length > 0;
            return (
              <Card
                key={card.key}
                heading={isOpen ? card.heading : null}
                text={<PlaceSentence sentence={card.nextStep} whisparrBase={whisparrBase} />}
                steps={card.steps?.map((step) => (
                  <li key={step}>
                    <PlaceSentence sentence={step} whisparrBase={whisparrBase} />
                  </li>
                ))}
              >
                <ul className="list-none">
                  {card.rows.map((row, at) => (
                    <FileRow
                      key={row.path}
                      row={row}
                      isDivided={isOpen || at > 0}
                      isLatest={row.path === answered}
                      isBesideTryAgain={open.some((other) => other.canRetry)}
                      unavailable={unavailable ?? setupReason}
                      busy={row.path === files.retrying}
                      whisparrBase={whisparrBase}
                      onRetry={files.retry}
                    />
                  ))}
                </ul>
              </Card>
            );
          })}
          {hasUnlistedFiles && (
            <Card
              heading={IMPORT_SCAN_TITLE}
              text={
                <NamingControl
                  sentence={importFilesNotListed(listed > 0)}
                  control={IMPORT_DISMISS}
                />
              }
            />
          )}
        </ul>
      )}
      {confirming !== undefined && (
        <PortaledConfirm
          label={IMPORT_DISMISS}
          message={IMPORT_DISMISS_CONFIRM}
          // Nothing in Cove brings the list back.
          destructive
          onConfirm={() => {
            setConfirming(undefined);
            files.dismiss(confirming);
          }}
          onCancel={() => {
            setConfirming(undefined);
          }}
        />
      )}
    </WaitingList>
  );
}

function Card({
  heading,
  text,
  steps,
  children,
}: Readonly<{
  /** Null where no file of the card still waits. Its text is not drawn then either. */
  heading: string | null;
  text: ReactNode;
  /** List items that are numbered below the text. */
  steps?: ReactNode;
  children?: ReactNode;
}>) {
  const headingId = useId();
  return (
    <li
      aria-labelledby={heading === null ? undefined : headingId}
      className="overflow-hidden rounded-xl border border-border bg-card"
    >
      {heading !== null && (
        <div className="px-3 py-3">
          <h5 id={headingId} className={NOTICE_TITLE_CLASS}>
            {heading}
          </h5>
          <p className="mt-1 text-sm text-secondary">{text}</p>
          {steps !== undefined && (
            <ol className="mt-1 list-decimal space-y-1 pl-5 text-sm text-secondary">{steps}</ol>
          )}
        </div>
      )}
      {children}
    </li>
  );
}

/** A sentence with the name of a control on this page set apart. */
function NamingControl({ sentence, control }: Readonly<{ sentence: string; control: string }>) {
  const at = sentence.indexOf(control);
  if (at === -1) return <PlaceSentence sentence={sentence} />;
  return (
    <>
      <PlaceSentence sentence={sentence.slice(0, at)} />
      <span className="font-medium text-foreground">{control}</span>
      {sentence.slice(at + control.length)}
    </>
  );
}

function FileRow({
  row,
  isDivided,
  isLatest,
  isBesideTryAgain,
  unavailable,
  busy,
  whisparrBase,
  onRetry,
}: Readonly<{
  row: ImportFileRow;
  /** Draws a line above the row. */
  isDivided: boolean;
  /** Whether the last answer was about this file. */
  isLatest: boolean;
  /** Whether a file of the same card can be tried again. */
  isBesideTryAgain: boolean;
  /** Why the file cannot be tried again now, or null. */
  unavailable: string | null;
  /** Whether it is being tried again. */
  busy: boolean;
  whisparrBase: string;
  onRetry: (target: ImportRetryRequest) => void;
}>) {
  // An answer can take the button away, or move the row to another card.
  const place = useKeptFocus<HTMLLIElement>(isLatest, false);
  return (
    <li
      ref={place}
      tabIndex={-1}
      aria-label={row.path}
      className={`px-3 py-2 outline-none ${isDivided ? "border-t border-border/40" : ""}`}
    >
      <FileLine
        row={row}
        isBesideTryAgain={isBesideTryAgain}
        unavailable={unavailable}
        busy={busy}
        whisparrBase={whisparrBase}
        onRetry={onRetry}
      />
    </li>
  );
}

function FileLine({
  row: { root, path, canRetry, state },
  isBesideTryAgain,
  unavailable,
  busy,
  whisparrBase,
  onRetry,
}: Readonly<{
  row: ImportFileRow;
  isBesideTryAgain: boolean;
  unavailable: string | null;
  busy: boolean;
  whisparrBase: string;
  onRetry: (target: ImportRetryRequest) => void;
}>) {
  const fileName = fileNameIn(path);
  const heading = (
    <p className="text-sm font-medium text-foreground" title={path}>
      {fileName}
    </p>
  );
  switch (state.kind) {
    case "imported":
      return (
        <div style={ANYWHERE}>
          {heading}
          <p className="flex items-center gap-1.5 text-xs text-secondary">
            <Mark mark="done" className="h-3.5 w-3.5 shrink-0" />
            <span>{IMPORT_IMPORTED}</span>
          </p>
        </div>
      );
    case "notTried":
      return (
        <div style={ANYWHERE}>
          {heading}
          <ProblemLine
            sentence={IMPORT_NOT_TRIED}
            size="xs"
            whisparrBase={whisparrBase}
            className=""
          />
        </div>
      );
    case "listed":
      return (
        <div className="flex flex-col gap-x-4 gap-y-2 sm:flex-row sm:items-center sm:justify-between">
          <div className="min-w-0" style={ANYWHERE}>
            {heading}
            <p className="font-mono text-xs text-secondary">
              {path.slice(0, -fileName.length - 1)}
            </p>
            {state.problem !== null && (
              <ProblemLine
                sentence={state.problem}
                size="xs"
                whisparrBase={whisparrBase}
                className="mt-0.5"
              />
            )}
          </div>
          {canRetry ? (
            <DisabledControl
              name={busy ? IMPORT_TRYING_AGAIN : TRY_AGAIN}
              nameSuffix={path}
              variant="ghost"
              className={ROW_BUTTON_CLASS}
              reason={unavailable}
              busy={busy}
              onClick={() => {
                onRetry({ root, path });
              }}
            />
          ) : (
            isBesideTryAgain && (
              <p className="shrink-0 text-xs text-secondary">{IMPORT_CANNOT_TRY_AGAIN}</p>
            )
          )}
        </div>
      );
  }
}
