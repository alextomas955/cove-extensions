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

export interface OfferedAdd {
  /** `anchor` is the control the panel opens beside. */
  readonly onAdd: (anchor: HTMLElement) => void;
  readonly inFlight: boolean;
  readonly failure: string | null;
}

// Inline, because Cove's Tailwind never scans this bundle.
const SENTENCE_WIDTH = { maxWidth: "40rem" };

// The panel Cove draws in place of an empty Videos tab on a studio's page.
const PANEL_CLASS =
  "flex flex-col items-center justify-center gap-3 rounded-xl border border-dashed border-border bg-card/40 px-4 py-12 text-center text-muted";

export function StatedReason({
  kind,
  sentence,
  filtersActive,
  searchActive,
  onClearFilters,
  onClearSearch,
  add,
  setupReason,
}: Readonly<{
  kind: GridReason["kind"];
  sentence: string;
  filtersActive: boolean;
  searchActive: boolean;
  onClearFilters: () => void;
  onClearSearch: () => void;
  add: OfferedAdd;
  setupReason: string | null;
}>) {
  const { failed, replacesTheGrid, clears, addIsOffered } = lookOf(kind);
  if (!replacesTheGrid) {
    return (
      <div className="mb-3">
        <RefusalNotice reason={sentence} />
      </div>
    );
  }

  return (
    <div className={PANEL_CLASS}>
      {/* The library row and the entity menu draw this refusal with the same mark. */}
      {kind === "noInstanceConnected" ? (
        <div className="text-sm" style={SENTENCE_WIDTH}>
          <RefusalNotice reason={sentence} />
        </div>
      ) : (
        <p
          role={failed ? "alert" : undefined}
          className="text-sm text-secondary"
          style={SENTENCE_WIDTH}
        >
          <PlaceSentence sentence={sentence} />
        </p>
      )}
      {addIsOffered && (
        <OutcomeLine
          outcome={add.failure === null ? null : { mark: "problem", sentence: add.failure }}
        />
      )}
      <div className="flex items-center gap-2">
        {clears !== "nothing" && filtersActive && (
          <DisabledControl
            name={MISSING_CLEAR_FILTERS}
            variant="ghost"
            reason={null}
            onClick={onClearFilters}
          />
        )}
        {clears === "filtersAndSearch" && searchActive && (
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
