/**
 * Every figure comes from the answers the badges already hold, so the row asks for nothing and
 * cannot disagree with them.
 */
import { useEffect, useState } from "react";

import { stateSelectionResult, useSelectionResult } from "../common/lib/selectionResultStore";
import { useAccess } from "../common/lib/useAccess";
import { connectionSentence } from "../common/lib/setupState";
import { useSetup, useSetupReadAgain } from "../common/lib/useSetup";
import { TRY_AGAIN, WAITING_FOR_WHISPARR } from "../common/ui/copy";
import { DisabledControl } from "../common/ui/DisabledControl";
import { Notice, noticeTextOf } from "../common/ui/Notice";
import { CoveLinksContext } from "../common/ui/PlaceSentence";
import { ResultLine } from "../common/ui/ResultLine";
import { FILE_MARKER, NOT_LINKED_MARKER, STATE_VOCABULARY } from "../common/ui/stateVocabulary";
import type { LibraryCardKind } from "../wire";
import { registerStatusRow, rereadCardStatusPage } from "./cardStatusStore";
import { pageFigures, rowStateFor, type PageFigures, type RowState } from "./libraryTally";
import { useLibraryStatusOn } from "./libraryToggleStore";
import { PAGE_REFUSAL_READS_AGAIN, PAGE_REFUSAL_SENTENCES, type ListContext } from "./pageReasons";
import { useLibraryTally } from "./useLibraryTally";
import { noUsableIdHelp } from "./libraryCopy";
import { Strip, StripContent } from "./StatusStrip";

type Props = Readonly<ListContext>;
type KindProps = Props & Readonly<{ kind: LibraryCardKind }>;

function LibraryStatusRow(props: Readonly<KindProps>) {
  // Held here, so help the user opened stays open after the status was hidden and shown again.
  const [helpOpen, setHelpOpen] = useState(false);
  const statusOn = useLibraryStatusOn();
  return (
    <>
      <SelectionResultLine kind={props.kind} inset={props.listKey === undefined} />
      {statusOn && (
        <ShownStatusRow
          {...props}
          helpOpen={helpOpen}
          onToggleHelp={() => setHelpOpen(!helpOpen)}
        />
      )}
    </>
  );
}

function SelectionResultLine({
  kind,
  inset,
}: Readonly<{
  kind: LibraryCardKind;
  /** Cove insets the toolbar of a list page, and not the one in a detail page. */
  inset: boolean;
}>) {
  const result = useSelectionResult(kind);
  const { canOpenSettings } = useAccess(result !== null);
  const margin = inset ? "mx-1 mt-1" : "mb-1";
  return (
    <CoveLinksContext value={canOpenSettings}>
      <div className={result === null ? undefined : margin}>
        <ResultLine result={result} onDismiss={() => stateSelectionResult(null)} />
      </div>
    </CoveLinksContext>
  );
}

function ShownStatusRow({
  kind,
  totalCount,
  isLoading,
  filter,
  listKey,
  helpOpen,
  onToggleHelp,
}: Readonly<KindProps & Readonly<{ helpOpen: boolean; onToggleHelp: () => void }>>) {
  const { tally, registered, answered, settled, source, refusal } = useLibraryTally(kind);
  const setupAgain = useSetupReadAgain();

  useEffect(() => registerStatusRow(kind), [kind]);

  // A page is read a batch at a time, so a reason can cover all of its cards or only some. It is
  // stated while any card on screen has no answer.
  const established = tally.counted - tally.states.statusUnknown;
  const isNotConnected = established < answered && refusal === "noInstanceConnected";
  const setup = useSetup(isNotConnected).state;
  const connection = isNotConnected ? connectionSentence(setup) : null;
  const refusalSentence =
    established < answered ? (connection ?? PAGE_REFUSAL_SENTENCES[refusal]) : null;
  // A page where every card is Not linked was not refused, so it still draws its figures.
  const refusedWhole = established === 0 ? refusalSentence : null;
  const coveLinks = useAccess(refusalSentence !== null).canOpenSettings;

  const page = { totalCount, isLoading, filter, listKey, registered, answered, settled };
  const state = rowStateFor(page, refusedWhole);
  const figures = pageFigures({ kind, tally, page, statesAReason: refusalSentence !== null });

  const plainReason = refusal === "statusNotPermitted" ? refusalSentence : null;

  const drawsStrip = state.kind === "refused" ? plainReason !== null : state.kind !== "nothing";

  // The server holds a setup reading that found Whisparr unreachable for some seconds and answers
  // every card read from it, so the setup is read again first.
  const notice =
    refusalSentence === null || plainReason !== null ? null : (
      <Notice tone="problem" text={noticeTextOf(refusalSentence)} wide heading="h2">
        {PAGE_REFUSAL_READS_AGAIN[refusal] && (
          <DisabledControl
            name={TRY_AGAIN}
            reason={setupAgain.pending ? WAITING_FOR_WHISPARR : null}
            onClick={() => setupAgain.readAgain(() => rereadCardStatusPage(kind))}
            variant="ghost"
            className="shrink-0 justify-center"
          />
        )}
      </Notice>
    );

  return (
    <CoveLinksContext value={coveLinks}>
      {(drawsStrip || notice !== null) && (
        <div className={`space-y-1 ${listKey === undefined ? "mx-1 mt-1" : ""}`}>
          {notice}
          {drawsStrip && (
            <Strip>
              <StripContent
                state={state}
                figures={figures}
                notLinkedHelp={noUsableIdHelp(kind, source)}
                helpOpen={helpOpen}
                onToggleHelp={onToggleHelp}
                reason={plainReason}
              />
            </Strip>
          )}
        </div>
      )}
      {/* The visible row changes on every batch. Only this copy is live, so a screen reader
          hears the result and not every subtotal. */}
      <div role="status" aria-live="polite" className="sr-only">
        <Announcement state={state} figures={figures} reason={refusalSentence} />
      </div>
    </CoveLinksContext>
  );
}

function Announcement({
  state,
  figures,
  reason,
}: Readonly<{ state: RowState; figures: PageFigures; reason: string | null }>) {
  switch (state.kind) {
    case "nothing":
    case "checking":
      return null;
    case "noCardSlot":
    case "refused":
      return state.sentence;
    case "figures":
      break;
  }

  const { states, notLinked, files, scope, counting } = figures;
  if (counting) return null;
  return (
    <>
      <p>{scope}</p>
      <ul>
        {states.map(({ state: counted, count }) => (
          <li key={counted}>
            {count} {STATE_VOCABULARY[counted].label}
          </li>
        ))}
        {notLinked !== 0 && (
          <li>
            {notLinked} {NOT_LINKED_MARKER.label}
          </li>
        )}
        {files !== 0 && (
          <li>
            {files} {FILE_MARKER.label}
          </li>
        )}
      </ul>
      {reason !== null && <p>{reason}</p>}
    </>
  );
}

// Cove spreads its list context as top-level props.

export function WhisparrVideoLibraryRow(props: Readonly<Props>) {
  return <LibraryStatusRow kind="video" {...props} />;
}

export function WhisparrStudioLibraryRow(props: Readonly<Props>) {
  return <LibraryStatusRow kind="studio" {...props} />;
}

export function WhisparrPerformerLibraryRow(props: Readonly<Props>) {
  return <LibraryStatusRow kind="performer" {...props} />;
}
