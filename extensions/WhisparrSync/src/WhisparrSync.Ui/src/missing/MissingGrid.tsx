/**
 * The card grid and the count line above it. The first read draws a spinner and every later one
 * keeps the previous page on screen, so the grid never blanks between pages.
 */
import { AsyncRegion } from "../common/ui/AsyncRegion";
import { deriveAsyncRegionState, type AsyncRead } from "../common/ui/asyncRegionLogic";
import type { MissingPageView, MonitorScope } from "../wire";
import type { MultiSelectToggleHandler } from "@cove/runtime/components";
import { MissingCard } from "./MissingCard";
import { runCovers, type MissingRun } from "./missingRunLogic";
import type { CardActionState } from "./missingCardLogic";
import { MissingGridStates } from "./MissingGridStates";
import {
  deriveGridState,
  describeGridState,
  fillNames,
  type MissingGridStateKind,
} from "./missingStatesLogic";

interface MissingGridAdd {
  /** Opens the panel of ways to add the entity, or null where no add is offered. */
  readonly onAdd: (() => void) | null;
  readonly inFlight: boolean;
  /** What the last add answered, or null while it has answered nothing. */
  readonly refusal: string | null;
}

export interface MissingGridSurroundings {
  readonly provider: string;
  readonly entityName: string;
  readonly filtersActive: boolean;
  readonly searchActive: boolean;
  readonly scope: MonitorScope | null | undefined;
  readonly onRefresh: (() => void) | null;
  readonly onClearFilters: (() => void) | null;
  readonly onClearSearch: (() => void) | null;
  readonly add: MissingGridAdd;
}

export interface MissingGridCards {
  readonly selected: ReadonlySet<string>;
  /** A selection is in progress, so every card shows its control rather than only the hovered one. */
  readonly selecting: boolean;
  readonly onToggleSelect: MultiSelectToggleHandler<string>;
  /** Keyed as the provider issued the scene identifier. */
  readonly actions: Readonly<Record<string, CardActionState>>;
  /** The run this browser started and is still waiting on, or null where none is. */
  readonly running: MissingRun | null;
  readonly onMonitor: (providerSceneId: string) => void;
  readonly onSearch: (providerSceneId: string) => void;
}

// Inline rather than a utility: the responsive column classes Cove's own grid uses are absent
// from the host stylesheet and would render nothing. The minimum is the host's own card width.
const GRID_TEMPLATE_COLUMNS = "repeat(auto-fill, minmax(var(--card-min-width, 240px), 1fr))";

// The reasons no retry and no change of view could answer.
const NEVER_ANSWERS: ReadonlySet<MissingGridStateKind> = new Set([
  "noProviderIdForEntity",
  "noMetadataProviderConfigured",
  "noInstanceConnected",
]);

export function MissingGrid({
  read,
  view,
  surroundings,
  cards: wiring,
}: Readonly<{
  read: AsyncRead;
  view: MissingPageView | null;
  surroundings: MissingGridSurroundings;
  cards: MissingGridCards;
}>) {
  const cards = view?.cards ?? [];
  const kind = deriveGridState({ read, view, ...surroundings });
  const state = kind === null ? null : describeGridState(kind);

  const stated =
    kind === null || state === null ? null : (
      <MissingGridStates
        kind={kind}
        sentence={fillNames(state.sentence, surroundings.provider, surroundings.entityName)}
        // One notice for the whole page, never one per card.
        affectedControls={state.replacesTheGrid ? 1 : Math.max(1, cards.length)}
        actions={{
          onRefresh: surroundings.onRefresh,
          onClearFilters: surroundings.onClearFilters,
          onClearSearch: surroundings.onClearSearch,
          onAdd: surroundings.add.onAdd,
          addInFlight: surroundings.add.inFlight,
          addRefusal: surroundings.add.refusal,
        }}
      />
    );

  // A surface with no possible answer is omitted, not given an empty state that would read as a
  // factual zero.
  const canAnswer = kind === null || !NEVER_ANSWERS.has(kind);
  const replacesTheGrid = state?.replacesTheGrid === true;
  // The region carries the reason in its own empty, failed or outage slot where it has one. The
  // rest are stated above it, as is every reason whose region is omitted.
  const statedAboveTheRegion =
    stated !== null && (!canAnswer || (!replacesTheGrid && kind !== "readIsStale"));

  return (
    <>
      {statedAboveTheRegion ? stated : null}
      <AsyncRegion
        available={canAnswer}
        state={deriveAsyncRegionState(
          // A page that answered with no card counts as empty, not as content, so the reason is
          // stated instead of an empty grid.
          { ...read, hasContent: read.hasContent && cards.length > 0 },
        )}
        outageNotice={kind === "readIsStale" ? stated : null}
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
                onSearch={wiring.onSearch}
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
