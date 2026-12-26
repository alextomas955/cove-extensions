/** The strip of figures above the cards of a list page, and the sentences it draws in place of them. */
import type { CSSProperties, ReactNode } from "react";
import { ChevronDown, ChevronUp } from "lucide-react";
import { Spinner, StatusPill } from "@cove-extensions/ui-shared";

import { StateGlyph } from "../common/ui/StateGlyph";
import {
  NOT_LINKED_MARKER,
  STATE_VOCABULARY,
  type StateDescription,
} from "../common/ui/stateVocabularyLogic";
import { WhisparrHeading } from "../common/ui/WhisparrHeading";
import { DownloadedMark } from "./CardStatusBadge";
import type { PageFigures, RowState } from "./libraryTallyLogic";
import { CHECKING_WHISPARR } from "./libraryCopy";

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

export function Strip({ children }: Readonly<{ children: ReactNode }>) {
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

export function StripContent({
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
