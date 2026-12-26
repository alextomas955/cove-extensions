/** The sentence the grid states in place of its cards, or above them, with the controls for it. */
import {
  ADDING_TO_WHISPARR,
  ADD_TO_WHISPARR_CHOOSE,
  MISSING_CLEAR_FILTERS,
  MISSING_CLEAR_SEARCH,
} from "./missingCopy";
import { WAITING_FOR_WHISPARR } from "../common/ui/copy";
import { DisabledControl } from "../common/ui/DisabledControl";
import { OutcomeLine } from "../common/ui/OutcomeLine";
import { PlaceSentence } from "../common/ui/PlaceSentence";
import { RefusalNotice } from "../common/ui/RefusalNotice";
import { lookOf, type GridReason } from "./missingStatesLogic";

/** The add that an entity Whisparr does not have is offered. */
export interface OfferedAdd {
  /** Opens the panel of ways to add the entity beside the control `anchor`. */
  readonly onAdd: (anchor: HTMLElement) => void;
  readonly inFlight: boolean;
  /** Why the last add did not take, or null. */
  readonly failure: string | null;
}

// Inline because the host's Tailwind JIT never scans this bundle. A centred sentence wider than
// this is hard to follow across a line.
const SENTENCE_WIDTH = { maxWidth: "40rem" };

// The panel Cove draws in place of an empty Videos tab on a studio's page.
const PANEL_CLASS =
  "flex flex-col items-center justify-center gap-3 rounded-xl border border-dashed border-border bg-card/40 px-4 py-12 text-center text-muted";

export function StatedReason({
  kind,
  sentence,
  onClearFilters,
  onClearSearch,
  add,
  setupReason,
  coveLinks,
}: Readonly<{
  kind: GridReason["kind"];
  sentence: string;
  /** Null while no filter is in force. */
  onClearFilters: (() => void) | null;
  /** Null while no title search is in force. */
  onClearSearch: (() => void) | null;
  add: OfferedAdd;
  /** Why no add can be sent while a setup check fails, or null once every check passed. */
  setupReason: string | null;
  /** False for an account Cove shows no settings page to. */
  coveLinks: boolean;
}>) {
  const { failed, replacesTheGrid, clearingIsOffered, addIsOffered } = lookOf(kind);
  if (!replacesTheGrid) {
    return (
      <div className="mb-3">
        <RefusalNotice reason={sentence} coveLinks={coveLinks} />
      </div>
    );
  }

  return (
    <div className={PANEL_CLASS}>
      {/* The library row and the entity menu draw this refusal with the same mark. */}
      {kind === "noInstanceConnected" ? (
        <div className="text-sm" style={SENTENCE_WIDTH}>
          <RefusalNotice reason={sentence} coveLinks={coveLinks} />
        </div>
      ) : (
        <p
          role={failed ? "alert" : undefined}
          className="text-sm text-secondary"
          style={SENTENCE_WIDTH}
        >
          <PlaceSentence sentence={sentence} coveLinks={coveLinks} />
        </p>
      )}
      {addIsOffered && <OutcomeLine kind="error" sentence={add.failure} coveLinks={coveLinks} />}
      <div className="flex items-center gap-2">
        {clearingIsOffered && onClearFilters !== null && (
          <DisabledControl
            name={MISSING_CLEAR_FILTERS}
            variant="ghost"
            reason={null}
            onClick={onClearFilters}
          />
        )}
        {clearingIsOffered && onClearSearch !== null && (
          <DisabledControl
            name={MISSING_CLEAR_SEARCH}
            variant="ghost"
            reason={null}
            onClick={onClearSearch}
          />
        )}
        {addIsOffered && (
          <DisabledControl
            name={add.inFlight ? ADDING_TO_WHISPARR : ADD_TO_WHISPARR_CHOOSE}
            busy={add.inFlight}
            reason={setupReason ?? (add.inFlight ? WAITING_FOR_WHISPARR : null)}
            onClick={add.onAdd}
          />
        )}
      </div>
    </div>
  );
}
