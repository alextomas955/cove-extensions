/**
 * The full-width row under a list toolbar: how many cards on the page are in each state.
 *
 * It asks for nothing. Every figure comes from the answers the badges already hold, so the row
 * cannot report a page the badges are not drawing. A page that could not be answered for states
 * its reason here as well as on the toolbar control, because a button title is read only on hover.
 */
import { useEffect, useState, type CSSProperties, type ReactNode } from "react";
import { ChevronDown, ChevronUp } from "lucide-react";
import { Spinner, StatusPill } from "@cove-extensions/ui-shared";

import { useAccess } from "../common/lib/useAccess";
import { useSetupReadAgain } from "../common/lib/useSetup";
import { TRY_AGAIN, WAITING_FOR_WHISPARR } from "../common/ui/copy";
import { DisabledControl } from "../common/ui/DisabledControl";
import { Notice, noticeTextOf } from "../common/ui/Notice";
import { StateGlyph } from "../common/ui/StateGlyph";
import {
  FILE_MARKER,
  NOT_LINKED_MARKER,
  STATE_VOCABULARY,
  type StateDescription,
} from "../common/ui/stateVocabularyLogic";
import { WhisparrHeading } from "../common/ui/WhisparrHeading";
import type { LibraryCardKind } from "../wire";
import { DownloadedMark } from "./CardStatusBadge";
import { registerStatusRow, rereadCardStatusPage } from "./cardStatusStore";
import { pageFigures, rowStateFor, type PageFigures, type RowState } from "./libraryTallyLogic";
import { useLibraryStatusOn } from "./libraryToggleStore";
import {
  PAGE_REFUSAL_READS_AGAIN,
  PAGE_REFUSAL_SENTENCES,
  type ListContext,
} from "./pageReasonLogic";
import { useLibraryTally } from "./useLibraryTally";
import { CHECKING_WHISPARR, noUsableIdHelp } from "./libraryCopy";

const SENTENCE_CLASS = "text-xs text-secondary";

// One height for every one-line content, so the cards below do not move when the answers arrive.
const STRIP_STYLE: CSSProperties = { minHeight: 42 };

// The same pill the cards draw, so the row is the key to the marks below it.
function CountPill({
  description,
  count,
  children,
}: Readonly<{ description: StateDescription; count: number; children?: ReactNode }>) {
  return (
    <StatusPill variant={description.variant} icon={<StateGlyph iconKey={description.iconKey} />}>
      <span className="font-semibold tabular-nums text-foreground">{count}</span>
      <span className="text-secondary">{description.label}</span>
      {children}
    </StatusPill>
  );
}

function Checking() {
  return (
    <span className={`inline-flex items-center gap-2 ${SENTENCE_CLASS}`}>
      <Spinner />
      {CHECKING_WHISPARR}
    </span>
  );
}

function Strip({ children }: Readonly<{ children: ReactNode }>) {
  return (
    <div
      className="flex flex-wrap items-center gap-x-3 gap-y-2 rounded-lg border border-border bg-card/80 px-3 py-2"
      style={STRIP_STYLE}
    >
      <h2 className="flex">
        <WhisparrHeading className="text-xs font-medium uppercase tracking-wide text-secondary" />
      </h2>
      {children}
    </div>
  );
}

type Props = Readonly<ListContext>;
type KindProps = Props & Readonly<{ kind: LibraryCardKind }>;

function LibraryStatusRow(props: KindProps) {
  // Held here, so help the reader opened is still open after the status was hidden and shown again.
  const [helpOpen, setHelpOpen] = useState(false);
  return (
    useLibraryStatusOn() && (
      <ShownStatusRow
        {...props}
        helpOpen={helpOpen}
        onToggleHelp={() => {
          setHelpOpen(!helpOpen);
        }}
      />
    )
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
}: KindProps & Readonly<{ helpOpen: boolean; onToggleHelp: () => void }>) {
  const { tally, registered, answered, settled, source, refusal } = useLibraryTally(kind);
  const setupAgain = useSetupReadAgain();

  useEffect(() => registerStatusRow(kind), [kind]);

  // A page is read a batch at a time, so a reason can cover all of its cards or only some. It is
  // stated while any card on screen has no answer.
  const established = tally.counted - tally.states.statusUnknown;
  const refusalSentence = established < answered ? PAGE_REFUSAL_SENTENCES[refusal] : null;
  // A page where every card is Not linked was not refused, so it still draws its figures.
  const refusedWhole = established === 0 ? refusalSentence : null;
  // Read only while the row states a refusal, so a page that refuses nothing asks nothing of its own.
  const coveLinks = useAccess(refusalSentence !== null).canOpenSettings;

  const page = { totalCount, isLoading, filter, listKey, registered, answered, settled };
  const state = rowStateFor(page, refusedWhole);
  const figures = pageFigures({ kind, tally, page, statesAReason: refusalSentence !== null });

  // A missing permission is no fault to put right on this page, so it is stated as plain text.
  const plainReason = refusal === "statusNotPermitted" ? refusalSentence : null;

  const drawsStrip = state.kind === "refused" ? plainReason !== null : state.kind !== "nothing";

  // The server holds a setup reading that found Whisparr unreachable for some seconds and answers
  // every card read from it, so the setup is read again before the cards are.
  const notice =
    refusalSentence === null || plainReason !== null ? null : (
      <Notice
        tone="problem"
        text={noticeTextOf(refusalSentence)}
        coveLinks={coveLinks}
        wide
        heading="h2"
      >
        {PAGE_REFUSAL_READS_AGAIN[refusal] && (
          <DisabledControl
            name={TRY_AGAIN}
            reason={setupAgain.pending ? WAITING_FOR_WHISPARR : null}
            onClick={() => {
              setupAgain.readAgain(() => {
                rereadCardStatusPage(kind);
              });
            }}
            variant="ghost"
            className="shrink-0 justify-center"
          />
        )}
      </Notice>
    );

  return (
    <>
      {(drawsStrip || notice !== null) && (
        // The toolbar of a list page is inset from its container, and the one in a detail page is not.
        <div className={`space-y-1 ${listKey === undefined ? "mx-1 mt-1" : ""}`}>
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
          {notice}
        </div>
      )}
      {/* The visible row changes on every batch. Only this copy is live, and it changes once the page
          has settled, so a screen reader hears the result rather than every subtotal. */}
      <div role="status" aria-live="polite" className="sr-only">
        <Announcement state={state} figures={figures} reason={refusalSentence} />
      </div>
    </>
  );
}

function StripContent({
  state,
  figures,
  notLinkedHelp,
  helpOpen,
  onToggleHelp,
  reason,
}: Readonly<{
  state: RowState;
  figures: PageFigures;
  notLinkedHelp: string;
  helpOpen: boolean;
  onToggleHelp: () => void;
  /** Why some cards have no answer, where the strip states it, or null. */
  reason: string | null;
}>) {
  switch (state.kind) {
    case "nothing":
      return null;
    case "checking":
      return <Checking />;
    case "noCardSlot":
    case "refused":
      return <p className={SENTENCE_CLASS}>{state.sentence}</p>;
    case "figures":
      break;
  }

  const { states, notLinked, files, scope, counting } = figures;
  // A figure still climbing is held back from full strength, and settles into it once the read is
  // done. It never carries the meaning by itself - the spinner and its sentence do that - so a
  // reader who cannot see the difference loses nothing.
  return (
    <>
      <span className={SENTENCE_CLASS}>{scope}</span>
      <span
        className={`flex flex-wrap items-center gap-2 transition-opacity ${counting ? "opacity-60" : ""}`}
      >
        {states.map(({ state: drawn, count }) => (
          <CountPill key={drawn} description={STATE_VOCABULARY[drawn]} count={count} />
        ))}
        {notLinked !== 0 && (
          <button
            type="button"
            aria-expanded={helpOpen}
            onClick={onToggleHelp}
            className="inline-flex min-h-11 items-center rounded-full py-px sm:min-h-0"
          >
            <CountPill description={NOT_LINKED_MARKER} count={notLinked}>
              {helpOpen ? (
                <ChevronUp className="h-3.5 w-3.5" aria-hidden="true" />
              ) : (
                <ChevronDown className="h-3.5 w-3.5" aria-hidden="true" />
              )}
            </CountPill>
          </button>
        )}
        {files !== 0 && (
          <span className="inline-flex border-l border-border pl-3">
            <DownloadedMark count={files} />
          </span>
        )}
      </span>
      {/* A page is answered a batch at a time, so a subtotal is on screen well before the read
          finishes and reads exactly like a finished one. */}
      {counting && <Checking />}
      {notLinked > 0 && helpOpen && <p className={`w-full ${SENTENCE_CLASS}`}>{notLinkedHelp}</p>}
      {reason !== null && <p className={`w-full ${SENTENCE_CLASS}`}>{reason}</p>}
    </>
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

// The host spreads its list context as top-level props, the same context the toolbar control reads.

export function WhisparrVideoLibraryRow(props: Props) {
  return <LibraryStatusRow kind="video" {...props} />;
}

export function WhisparrStudioLibraryRow(props: Props) {
  return <LibraryStatusRow kind="studio" {...props} />;
}

export function WhisparrPerformerLibraryRow(props: Props) {
  return <LibraryStatusRow kind="performer" {...props} />;
}
