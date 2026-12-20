/**
 * The card grid and the count line above it. The first read draws a spinner and every later one
 * keeps the previous page on screen, so the grid never blanks between pages.
 *
 * A reason the grid states is rendered once rather than on every card, so `RefusalNotice` takes a
 * count of the controls it covers instead of being mounted per card.
 */
import type { ReactNode } from "react";
import { useQuery } from "@tanstack/react-query";

import {
  ADDING_TO_WHISPARR,
  ADD_TO_WHISPARR_CHOOSE,
  MISSING_CLEAR_FILTERS,
  MISSING_CLEAR_SEARCH,
  WAITING_FOR_WHISPARR,
} from "../common/ui/copy";
import { AsyncRegion } from "../common/ui/AsyncRegion";
import { DisabledControl } from "../common/ui/DisabledControl";
import { OutcomeLine } from "../common/ui/OutcomeLine";
import { PlaceSentence } from "../common/ui/PlaceSentence";
import { RefusalNotice } from "../common/ui/RefusalNotice";
import { deriveAsyncRegionState, type AsyncRead } from "../common/ui/asyncRegionLogic";
import { whisparrSyncGetAccessOptions, type MissingPageView } from "../wire";
import { retryUnlessRefused } from "../common/lib/wireErrors";
import { EntityCardGrid, type MultiSelectToggleHandler } from "@cove/runtime/components";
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
  /** The read of the ways to add the entity is in flight, so the panel has not opened yet. */
  readonly offerReading: boolean;
  /** Why no add can be sent while a setup check fails, or null once every check passed. */
  readonly setupReason: string | null;
  /** What the last add answered, or null while it has answered nothing. */
  readonly refusal: string | null;
}

interface MissingGridSurroundings {
  readonly provider: string;
  readonly entityName: string;
  /** Null while no facet is picked. */
  readonly onClearFilters: (() => void) | null;
  /** Null while no title search is in force. */
  readonly onClearSearch: (() => void) | null;
  readonly add: MissingGridAdd;
  /** The control that asks Whisparr for the rest of the entity's scenes, drawn where a state offers it. */
  readonly addWithoutMonitoring: ReactNode;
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

// The host grid defaults to a narrower card than its own video cards take.
const CARD_MIN_WIDTH = "var(--card-min-width, 240px)";

// Inline because the host's Tailwind JIT never scans this bundle. A centred sentence wider than
// this is hard to follow across a line.
const SENTENCE_WIDTH = { maxWidth: "40rem" };

// The panel Cove draws in place of an empty Videos tab on a studio's page.
const PANEL_CLASS =
  "flex flex-col items-center justify-center gap-3 rounded-xl border border-dashed border-border bg-card/40 px-4 py-12 text-center text-muted";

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
        // Drawn as the library row and the entity menu draw the same refusal.
        refusal={kind === "noInstanceConnected"}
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
          <EntityCardGrid minCardWidth={CARD_MIN_WIDTH}>
            {cards.map((card) => (
              <MissingCard
                key={card.providerSceneId}
                card={card}
                provider={surroundings.provider}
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
          </EntityCardGrid>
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
  refusal,
  surroundings,
}: Readonly<{
  state: MissingGridState;
  /** The state's own sentence with the provider and entity names filled in. */
  sentence: string;
  /** How many controls on screen the reason applies to, so a reason covering none renders nothing. */
  affectedControls: number;
  /** The sentence is a refusal, drawn with the warning mark in the panel. */
  refusal: boolean;
  surroundings: MissingGridSurroundings;
}>) {
  // Cove shows its settings pages only to an account that may change Cove's own settings.
  const access = useQuery({ ...whisparrSyncGetAccessOptions(), retry: retryUnlessRefused });
  if (!state.replacesTheGrid) {
    return <RefusalNotice reason={sentence} affectedControls={affectedControls} />;
  }

  const { add, onClearFilters, onClearSearch } = surroundings;
  const { onAdd } = add;
  return (
    <div className={PANEL_CLASS}>
      {refusal ? (
        <div className="text-sm" style={SENTENCE_WIDTH}>
          <RefusalNotice reason={sentence} />
        </div>
      ) : (
        <p
          role={state.failed ? "alert" : undefined}
          className="text-sm text-secondary"
          style={SENTENCE_WIDTH}
        >
          <PlaceSentence sentence={sentence} coveLinks={access.data?.canOpenSettings === true} />
        </p>
      )}
      {state.listEveryIsOffered ? (
        <div className="flex flex-col items-center gap-2 text-sm">
          {surroundings.addWithoutMonitoring}
        </div>
      ) : null}
      {state.addIsOffered ? <OutcomeLine kind="error" sentence={add.refusal} /> : null}
      <div className="flex items-center gap-2">
        {state.clearFiltersIsOffered && onClearFilters !== null ? (
          <DisabledControl
            name={MISSING_CLEAR_FILTERS}
            variant="ghost"
            reason={null}
            onClick={onClearFilters}
          />
        ) : null}
        {state.clearSearchIsOffered && onClearSearch !== null ? (
          <DisabledControl
            name={MISSING_CLEAR_SEARCH}
            variant="ghost"
            reason={null}
            onClick={onClearSearch}
          />
        ) : null}
        {state.addIsOffered && onAdd !== null ? (
          <DisabledControl
            name={add.inFlight ? ADDING_TO_WHISPARR : ADD_TO_WHISPARR_CHOOSE}
            variant="ghost"
            busy={add.inFlight || add.offerReading}
            reason={
              add.setupReason ?? (add.inFlight || add.offerReading ? WAITING_FOR_WHISPARR : null)
            }
            onClick={onAdd}
          />
        ) : null}
      </div>
    </div>
  );
}
