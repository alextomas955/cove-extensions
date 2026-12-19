/**
 * The card grid and the count line above it. The first read draws a spinner and every later one
 * keeps the previous page on screen, so the grid never blanks between pages.
 *
 * A reason the grid states is rendered once rather than on every card, so `RefusalNotice` takes a
 * count of the controls it covers instead of being mounted per card.
 */
import type { ReactNode } from "react";

import {
  ACTION_REFRESH,
  ADDING_TO_WHISPARR,
  ADD_TO_WHISPARR_CHOOSE,
  MISSING_CLEAR_FILTERS,
  MISSING_CLEAR_SEARCH,
} from "../common/ui/copy";
import { AsyncRegion } from "../common/ui/AsyncRegion";
import { OFF_SCREEN } from "../common/ui/offScreen";
import { RefusalNotice } from "../common/ui/RefusalNotice";
import { SettingsPathSentence } from "../common/ui/SettingsPathSentence";
import { deriveAsyncRegionState, type AsyncRead } from "../common/ui/asyncRegionLogic";
import type { MissingPageView } from "../wire";
import type { MultiSelectToggleHandler } from "@cove/runtime/components";
import { MissingCard } from "./MissingCard";
import type { CatalogueGap } from "./missingIngestLogic";
import { runCovers, type MissingRun } from "./missingRunLogic";
import type { CardActionState } from "./missingCardLogic";
import {
  describeGridState,
  fillNames,
  type MissingGridState,
  type MissingGridStateKind,
} from "./missingStatesLogic";

interface MissingGridAdd {
  /**
   * Opens the panel of ways to add the entity beside the control at `anchor`, or null where no add
   * is offered.
   */
  readonly onAdd: ((anchor: DOMRect) => void) | null;
  readonly inFlight: boolean;
  /** Why no add can be sent while a setup check fails, or null once every check passed. */
  readonly setupReason: string | null;
  /** What the last add answered, or null while it has answered nothing. */
  readonly refusal: string | null;
}

interface MissingGridSurroundings {
  readonly provider: string;
  readonly entityName: string;
  readonly onRefresh: (() => void) | null;
  readonly onClearFilters: (() => void) | null;
  readonly onClearSearch: (() => void) | null;
  readonly add: MissingGridAdd;
  /** The control that asks Whisparr for the rest of the entity's list, drawn where a state offers it. */
  readonly listEveryScene: ReactNode;
}

interface MissingGridCards {
  readonly selected: ReadonlySet<string>;
  /** A selection is in progress, so every card shows its control rather than only the hovered one. */
  readonly selecting: boolean;
  readonly onToggleSelect: MultiSelectToggleHandler<string>;
  /** Keyed as the provider issued the scene identifier. */
  readonly actions: Readonly<Record<string, CardActionState>>;
  /** The run this browser started and is still waiting on, or null where none is. */
  readonly running: MissingRun | null;
  readonly onMonitor: (providerSceneId: string) => void;
  readonly onUnmonitor: (providerSceneId: string) => void;
  readonly onSearch: (providerSceneId: string) => void;
  /** Why no card verb can be sent while a setup check fails, or null once every check passed. */
  readonly setupReason: string | null;
}

// Inline rather than a utility: the responsive column classes Cove's own grid uses are absent
// from the host stylesheet and would render nothing. The minimum is the host's own card width.
const GRID_TEMPLATE_COLUMNS = "repeat(auto-fill, minmax(var(--card-min-width, 240px), 1fr))";

// Inline for the same reason. A centred sentence wider than this is hard to follow across a line.
const SENTENCE_WIDTH = { maxWidth: "40rem" };

const CONTROL_CLASS =
  "rounded border border-border px-2.5 py-1.5 text-sm text-foreground hover:text-accent focus:outline-none focus:ring-2 focus:ring-accent";

export function MissingGrid({
  read,
  view,
  kind,
  gap,
  surroundings,
  cards: wiring,
}: Readonly<{
  read: AsyncRead;
  view: MissingPageView | null;
  /** The reason the grid states, or null where the cards themselves are the answer. */
  kind: MissingGridStateKind | null;
  /** How far Whisparr's list falls short of the source's, or null where it does not. */
  gap: CatalogueGap | null;
  surroundings: MissingGridSurroundings;
  cards: MissingGridCards;
}>) {
  const cards = view?.cards ?? [];
  const state = kind === null ? null : describeGridState(kind, gap);

  const stated =
    state === null ? null : (
      <StatedReason
        state={state}
        sentence={fillNames(state.sentence, surroundings.provider, surroundings.entityName)}
        // One notice for the whole page, never one per card.
        affectedControls={state.replacesTheGrid ? 1 : Math.max(1, cards.length)}
        surroundings={surroundings}
      />
    );

  const canAnswer = state?.noAnswerIsPossible !== true;
  const replacesTheGrid = state?.replacesTheGrid === true;
  // The region carries the reason in its own empty, failed or outage slot where it has one. The
  // rest are stated above it, as is every reason whose region is omitted.
  const statedAboveTheRegion =
    stated !== null && (!canAnswer || (!replacesTheGrid && kind !== "readIsStale"));

  return (
    <>
      {statedAboveTheRegion ? <div className="mb-3">{stated}</div> : null}
      <AsyncRegion
        available={canAnswer}
        state={deriveAsyncRegionState(
          // A page that answered with no card counts as empty, not as content, so the reason is
          // stated instead of an empty grid.
          { ...read, hasContent: read.hasContent && cards.length > 0 },
        )}
        outageNotice={kind === "readIsStale" ? <div className="mb-3">{stated}</div> : null}
        content={
          <div className="grid gap-3" style={{ gridTemplateColumns: GRID_TEMPLATE_COLUMNS }}>
            {cards.map((card) => (
              <MissingCard
                key={card.providerSceneId}
                card={card}
                selected={wiring.selected.has(card.providerSceneId)}
                selecting={wiring.selecting}
                onToggleSelect={(options) => {
                  wiring.onToggleSelect(card.providerSceneId, options);
                }}
                action={wiring.actions[card.providerSceneId]}
                inARun={runCovers(wiring.running, card.providerSceneId)}
                onMonitor={wiring.onMonitor}
                onUnmonitor={wiring.onUnmonitor}
                onSearch={wiring.onSearch}
                setupReason={wiring.setupReason}
              />
            ))}
          </div>
        }
        empty={stated}
        failed={stated}
      />
    </>
  );
}

// The sentence the grid states when it cannot show cards, and the one it states above them.
function StatedReason({
  state,
  sentence,
  affectedControls,
  surroundings,
}: Readonly<{
  state: MissingGridState;
  /** The state's own sentence with the provider and entity names filled in. */
  sentence: string;
  /** How many controls on screen the reason applies to, so a reason covering none renders nothing. */
  affectedControls: number;
  surroundings: MissingGridSurroundings;
}>) {
  if (!state.replacesTheGrid) {
    return <RefusalNotice reason={sentence} affectedControls={affectedControls} />;
  }

  const { add } = surroundings;
  const { onAdd } = add;
  return (
    <div className="mt-8 flex flex-col items-center justify-center gap-3 p-8 text-center">
      <p className="text-sm text-muted" style={SENTENCE_WIDTH}>
        <SettingsPathSentence sentence={sentence} />
      </p>
      {state.listEveryIsOffered ? (
        <div className="flex flex-col items-center gap-2 text-sm">
          {surroundings.listEveryScene}
        </div>
      ) : null}
      {!state.addIsOffered || add.refusal === null ? null : (
        <p role="status" aria-live="polite" className="text-xs text-red-400">
          <SettingsPathSentence sentence={add.refusal} />
        </p>
      )}
      <div className="flex items-center gap-2">
        {state.clearFiltersIsOffered && surroundings.onClearFilters !== null ? (
          <button type="button" onClick={surroundings.onClearFilters} className={CONTROL_CLASS}>
            {MISSING_CLEAR_FILTERS}
          </button>
        ) : null}
        {state.clearSearchIsOffered && surroundings.onClearSearch !== null ? (
          <button type="button" onClick={surroundings.onClearSearch} className={CONTROL_CLASS}>
            {MISSING_CLEAR_SEARCH}
          </button>
        ) : null}
        {state.addIsOffered && onAdd !== null ? (
          <button
            type="button"
            onClick={(event) => {
              onAdd(event.currentTarget.getBoundingClientRect());
            }}
            disabled={add.inFlight || add.setupReason !== null}
            title={add.setupReason ?? undefined}
            className={`${CONTROL_CLASS} disabled:opacity-60`}
          >
            {add.inFlight ? ADDING_TO_WHISPARR : ADD_TO_WHISPARR_CHOOSE}
            {add.setupReason === null ? null : <span style={OFF_SCREEN}>{add.setupReason}</span>}
          </button>
        ) : null}
        {state.refreshIsOffered && surroundings.onRefresh !== null ? (
          <button type="button" onClick={surroundings.onRefresh} className={CONTROL_CLASS}>
            {ACTION_REFRESH}
          </button>
        ) : null}
      </div>
    </div>
  );
}
