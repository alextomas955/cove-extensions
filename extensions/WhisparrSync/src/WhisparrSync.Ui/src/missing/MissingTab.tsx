/**
 * The catalogue tab, registered once and mounted on all three entity page types.
 *
 * The host passes an entity id and a navigate callback and nothing else, so the kind is read from
 * the address. A route this tab does not recognise states that rather than guessing a kind.
 *
 * Every visual is a host-emitted utility class, because an extension CSS bundle is page-global
 * and would leak onto every host page.
 */
import { useCallback, useEffect, useMemo, useState } from "react";

import {
  ADD_TO_WHISPARR_DID_NOT_TAKE,
  ASKING_FOR_EVERY_SCENE,
  catalogueNeverRead,
  catalogueStillArriving,
  catalogueStoppedShort,
  ENTRY_OFFER_NOT_READ,
  LIST_EVERY_SCENE,
  LIST_EVERY_SCENE_DID_NOT_TAKE,
  MISSING_PAGE_KIND_UNKNOWN,
  MISSING_PAGES,
  NO_AGREED_ROOT_FOR_THIS_ENTITY,
  NO_PROVIDER_ID_FOR_ENTITY,
  THE_METADATA_SOURCE,
  WHISPARR_HOLDS_NO_ADD_DEFAULTS,
} from "../common/ui/copy";
import { catalogueGap, type CatalogueGap } from "./missingIngestLogic";
import { MissingEntryDialog } from "./MissingEntryDialog";
import { missingEntryChoice, type MissingEntryChoice } from "./missingEntryLogic";
import { deriveGridState, fillNames } from "./missingStatesLogic";
import { selectionOutcomeLine } from "./missingSelectionLogic";
import type { MissingTrackOutcome, WhisparrEntityKind } from "../wire";
import { readEntityKind } from "./entityKindLogic";
import { DetailListPagination, useMultiSelect } from "@cove/runtime/components";
import { useSetupReadiness } from "../common/lib/useSetupReadiness";
import { OFF_SCREEN } from "../common/ui/offScreen";
import { RefusalNotice } from "../common/ui/RefusalNotice";
import { MissingGrid } from "./MissingGrid";
import { clampToReachable, pagerTotalFor } from "./missingPageLogic";
import { MissingSelectionBar } from "./MissingSelectionBar";
import { MissingToolbar } from "./MissingToolbar";
import { useMissing } from "./useMissing";
import { useMissingUrlState } from "./useMissingUrlState";

// What the panel offers when the read of the offer did not arrive: nothing, and why. The read is
// Cove's own route, so the sentence blames no other party.
const OFFER_NOT_READ: MissingEntryChoice = {
  rows: [],
  reason: ENTRY_OFFER_NOT_READ,
};

// What each answer to the add that tracks the entity's catalogue says, with its name slots still to
// fill. Total by type, so an outcome added to the wire enum fails this build.
const TRACK_REFUSAL: Record<MissingTrackOutcome, string> = {
  added: "",
  noIdentifier: NO_PROVIDER_ID_FOR_ENTITY,
  noAddDefaults: WHISPARR_HOLDS_NO_ADD_DEFAULTS,
  noAgreedRootForThisEntity: NO_AGREED_ROOT_FOR_THIS_ENTITY,
  refused: ADD_TO_WHISPARR_DID_NOT_TAKE,
  notStarted: ADD_TO_WHISPARR_DID_NOT_TAKE,
};

const GAP_SENTENCE: Record<CatalogueGap["cause"], (listed: number, counted: number) => string> = {
  arriving: catalogueStillArriving,
  stopped: catalogueStoppedShort,
  neverRead: catalogueNeverRead,
};

export function WhisparrMissingTab({ entityId }: Readonly<{ entityId: number }>) {
  const kind = readEntityKind(window.location.pathname);

  if (kind === null) {
    return <p className="text-sm text-muted">{MISSING_PAGE_KIND_UNKNOWN}</p>;
  }

  return <MissingTabFor kind={kind} coveId={entityId} />;
}

function MissingTabFor({ kind, coveId }: Readonly<{ kind: WhisparrEntityKind; coveId: number }>) {
  const [view, setView] = useMissingUrlState();

  const {
    state,
    refresh,
    pressCard,
    pressSelection,
    markAll,
    readEntryOffer,
    entryOffer,
    trackEntity,
    track,
  } = useMissing(kind, coveId, view);
  // Where the add control that opened the panel sits, or null while the panel is closed.
  const [choosingAt, setChoosingAt] = useState<DOMRect | null>(null);
  const setupReason = useSetupReadiness();
  const entityName = `this ${kind}`;
  const page = state.view;
  const provider = page?.providerName ?? THE_METADATA_SOURCE;

  const loadedPageIds = useMemo(
    () => (page?.cards ?? []).map((card) => card.providerSceneId),
    [page],
  );
  const items = useMemo(() => loadedPageIds.map((id) => ({ id })), [loadedPageIds]);

  // At the hook's preserve-on-items-change default of false, so the selection clears when the
  // page under it changes and a tick always means a scene on screen.
  const { selectedIds, toggle, selectIds, selectNone } = useMultiSelect(items);

  const onSelect = useCallback(
    (ids: readonly string[]) => {
      selectIds([...ids]);
    },
    [selectIds],
  );

  // The ticks are dropped once the run has finished, not when it starts: while it is under way the
  // cards it covers say so, and a reader who could not see which ones were picked would have no
  // idea what the run was working through.
  const gap = page === null ? null : catalogueGap(page, state.entity, state.arrival);
  const filtersActive = Object.keys(view.filters).length > 0;
  const searchActive = view.q !== "";
  const gridKind = deriveGridState({
    read: state.read,
    view: page,
    filtersActive,
    searchActive,
    entity: state.entity,
    arrival: state.arrival,
  });
  // In these states the grid states the gap in place of the cards, so the line would repeat it.
  const gapIsStatedByTheGrid =
    gridKind === "fullListNotRead" ||
    gridKind === "scenesStillArriving" ||
    gridKind === "scenesNotAddedYet";

  const listEveryScene = (
    <ListEveryScene
      inFlight={track.kind === "inFlight"}
      refused={track.kind === "refused"}
      setupReason={setupReason}
      onPress={() => {
        trackEntity("trackOnly");
      }}
    />
  );

  // The last page's only scene left the list, or the address named a page the list no longer has.
  const lastPageInstead =
    page !== null && page.cards.length === 0 && page.catalogueSize > 0 && view.page > page.lastPage
      ? page.lastPage
      : null;
  useEffect(() => {
    if (lastPageInstead !== null) setView({ ...view, page: lastPageInstead });
  }, [lastPageInstead, view, setView]);

  // The read and refusal `deriveGridState` turns into its noInstanceConnected state.
  const gridSaysNotConnected = !state.read.failed && page?.refusal === "noInstanceConnected";

  const runUnderWay = state.running !== null;
  const runFinished = !runUnderWay && state.bulk.kind === "atRest";
  useEffect(() => {
    if (runFinished) selectNone();
  }, [runFinished, selectNone]);

  return (
    <div className="mx-auto max-w-7xl px-4">
      {/* With nothing connected there is no list to search, refresh or mark, so the grid's
          sentence stands alone. */}
      {gridSaysNotConnected ? null : (
        <MissingToolbar
          view={view}
          onView={setView}
          onRefresh={refresh}
          onMonitorAll={() => {
            markAll("monitor");
          }}
          onUnmonitorAll={() => {
            markAll("unmonitor");
          }}
          catalogue={page === null ? undefined : { kind, view: page }}
          setupReason={setupReason}
          runUnderWay={runUnderWay}
        />
      )}
      {/* Stated once for the tab. Each control it disables carries it too, off screen. With nothing
          connected the grid already says so in place of the cards, so the tab states it there only. */}
      {setupReason === null || gridSaysNotConnected ? null : (
        <div className="mb-3">
          <RefusalNotice reason={setupReason} affectedControls={1} />
        </div>
      )}
      {/* Under the bar carrying the range, because it qualifies that figure: the list is short
          while Whisparr is still reading the entity's catalogue in, or for good once it stopped. */}
      {gap === null || gapIsStatedByTheGrid ? null : (
        <div className="mb-3 flex flex-wrap items-center gap-2 text-xs text-muted">
          <p role="status" aria-live="polite">
            {GAP_SENTENCE[gap.cause](gap.listed, gap.counted)}
          </p>
          {gap.cause === "neverRead" ? listEveryScene : null}
        </div>
      )}
      {gridSaysNotConnected ? null : (
        <MissingSelectionBar
          loadedPageIds={loadedPageIds}
          selected={selectedIds}
          outcome={state.bulk}
          line={selectionOutcomeLine(state.bulk, state.runRefusals, provider, entityName)}
          runUnderWay={runUnderWay}
          onSelect={onSelect}
          onUnmonitorSelection={() => {
            pressSelection("unmonitor", [...selectedIds]);
          }}
          onMonitorSelection={() => {
            pressSelection("monitor", [...selectedIds]);
          }}
          onSearchSelection={() => {
            pressSelection("search", [...selectedIds]);
          }}
          setupReason={setupReason}
        />
      )}
      <MissingGrid
        read={state.read}
        view={page}
        kind={gridKind}
        gap={gap}
        surroundings={{
          provider,
          entityName,
          onRefresh: refresh,
          listEveryScene,
          add: {
            onAdd: (anchor) => {
              setChoosingAt(anchor);
              readEntryOffer();
            },
            inFlight: track.kind === "inFlight",
            setupReason,
            refusal:
              track.kind === "refused"
                ? fillNames(TRACK_REFUSAL[track.outcome], provider, entityName)
                : null,
          },
          onClearFilters: () => {
            setView({ ...view, filters: {} });
          },
          onClearSearch: () => {
            setView({ ...view, q: "" });
          },
        }}
        cards={{
          selected: selectedIds,
          selecting: selectedIds.size > 0,
          onToggleSelect: toggle,
          actions: state.cardActions,
          running: state.running,
          onMonitor: (providerSceneId) => {
            pressCard("monitor", providerSceneId);
          },
          onUnmonitor: (providerSceneId) => {
            pressCard("unmonitor", providerSceneId);
          },
          onSearch: (providerSceneId) => {
            pressCard("search", providerSceneId);
          },
          setupReason,
        }}
      />
      {/* The panel opens once the offer has answered, so its rows are never a guess. A read that
          did not arrive opens it on the reason instead of leaving the press with no result. */}
      {choosingAt === null ||
      entryOffer.kind === "unread" ||
      entryOffer.kind === "reading" ? null : (
        <MissingEntryDialog
          kind={kind}
          anchor={choosingAt}
          choice={
            entryOffer.kind === "read" ? missingEntryChoice(entryOffer.offer) : OFFER_NOT_READ
          }
          onChoose={(mode) => {
            setChoosingAt(null);
            if (mode !== null) trackEntity(mode);
          }}
        />
      )}
      {page === null ? null : (
        <div className="mt-4">
          <DetailListPagination
            filter={{ page: clampToReachable(page.page, page), perPage: page.perPage }}
            onFilterChange={(filter) => {
              setView({ ...view, page: clampToReachable(filter.page ?? 1, page) });
            }}
            totalCount={pagerTotalFor(page)}
            ariaLabel={MISSING_PAGES}
          />
        </div>
      )}
    </div>
  );
}

function ListEveryScene({
  inFlight,
  refused,
  setupReason,
  onPress,
}: Readonly<{
  inFlight: boolean;
  refused: boolean;
  /** Why nothing can be sent while a setup check fails, or null once every check passed. */
  setupReason: string | null;
  onPress: () => void;
}>) {
  return (
    <>
      <button
        type="button"
        onClick={onPress}
        disabled={inFlight || setupReason !== null}
        title={setupReason ?? undefined}
        className="rounded border border-border px-2.5 py-1.5 text-sm text-foreground hover:text-accent focus:outline-none focus:ring-2 focus:ring-accent disabled:opacity-60"
      >
        {inFlight ? ASKING_FOR_EVERY_SCENE : LIST_EVERY_SCENE}
        {setupReason === null ? null : <span style={OFF_SCREEN}>{setupReason}</span>}
      </button>
      {refused ? (
        <p role="status" aria-live="polite" className="text-red-400">
          {LIST_EVERY_SCENE_DID_NOT_TAKE}
        </p>
      ) : null}
    </>
  );
}
