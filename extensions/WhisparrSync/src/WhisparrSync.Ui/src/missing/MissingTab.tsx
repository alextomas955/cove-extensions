/**
 * The catalogue tab, registered once and mounted on all three entity page types.
 *
 * The host passes an entity id and a navigate callback and nothing else, so the kind is read from
 * the address. A route this tab does not recognise states that rather than guessing a kind.
 *
 * Every visual is a host-emitted utility class, because an extension CSS bundle is page-global
 * and would leak onto every host page.
 */
import { useEffect, useMemo, useState } from "react";

import {
  ADD_TO_WHISPARR_DID_NOT_TAKE,
  ADD_TO_WHISPARR_NOT_CONFIRMED,
  catalogueCanStillGrow,
  catalogueStoppedShort,
  ENTRY_OFFER_NOT_READ,
  MISSING_PAGE_KIND_UNKNOWN,
  MISSING_PAGES,
  MISSING_PAGES_ABOVE,
  MISSING_TOOLBAR,
  NO_AGREED_ROOT_FOR_THIS_ENTITY,
  NO_PROVIDER_ID_FOR_ENTITY,
  ONLY_NEW_RELEASES_LISTED,
  SELECT_SHOWN,
  showUnmatchedVideos,
  THE_METADATA_SOURCE,
  unmatchedVideosLine,
  WHISPARR_HOLDS_NO_ADD_DEFAULTS,
} from "../common/ui/copy";
import { catalogueGap, type CatalogueGap } from "./missingIngestLogic";
import { MissingEntryDialog } from "./MissingEntryDialog";
import { missingEntryChoice, type MissingEntryChoice } from "./missingEntryLogic";
import { deriveGridState, fillNames } from "./missingStatesLogic";
import { selectionOutcomeLine } from "./missingSelectionLogic";
import type { MissingTrackOutcome, MissingUnmatchedVideos, WhisparrEntityKind } from "../wire";
import { readEntityKind } from "./entityKindLogic";
import {
  DetailListPagination,
  DetailListToolbar,
  getEntityCardMinWidthPx,
  useEntityCardSize,
  useKeySequence,
  useMultiSelect,
  type FindFilter,
} from "@cove/runtime/components";
import {
  useCanChangeWhisparr,
  useCanOpenSettings,
  useChangeReadiness,
} from "../common/lib/useSetupReadiness";
import { OutcomeLine } from "../common/ui/OutcomeLine";
import { InAppLink } from "../common/ui/PlaceSentence";
import { RefusalNotice } from "../common/ui/RefusalNotice";
import { EMPTY_STATE_CLASS } from "../common/ui/textRoles";
import { CatalogueNotice } from "./CatalogueNotice";
import {
  criteriaFor,
  filtersOf,
  findFilterOf,
  objectFilterOf,
  SORT_OPTIONS,
  viewChangeOf,
} from "./missingFindFilter";
import { MissingGrid } from "./MissingGrid";
import { MissingListActions } from "./MissingListActions";
import { MissingSelectionActions } from "./MissingSelectionActions";
import { useMissing } from "./useMissing";
import { useMissingUrlState } from "./useMissingUrlState";

// Cove keeps one card size for its whole library, and this is the name its Videos tab reads it by.
const CARD_SIZE_ENTITY = "videos";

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
  notConfirmed: ADD_TO_WHISPARR_NOT_CONFIRMED,
};

// The sentence above the cards of a list that is short for good or can still grow, or null where the
// notice says more or nothing is short.
function shortListLine(gap: CatalogueGap | null): string | null {
  if (gap?.counted == null) return null;
  switch (gap.cause) {
    case "canStillGrow":
      return catalogueCanStillGrow(gap.listed, gap.counted);
    case "stopped":
      return catalogueStoppedShort(gap.listed, gap.counted);
    case "notAsked":
    case "adding":
      return null;
  }
}

/**
 * The entity's Videos tab, narrowed to the videos with no ID from the source. Cove reads the filter
 * from the address. Alone, the endpoint criterion compares by substring, so the domain covers every
 * spelling of the source's address.
 */
function unmatchedVideosAddress({ sourceDomain }: MissingUnmatchedVideos): string {
  const query = new URLSearchParams({
    tab: "videos",
    filters: JSON.stringify({
      remoteIdCriterion: { value: sourceDomain, modifier: "EXCLUDES" },
    }),
  });
  return `${window.location.pathname}?${query.toString()}`;
}

export function WhisparrMissingTab({ entityId }: Readonly<{ entityId: number }>) {
  const kind = readEntityKind(window.location.pathname);

  if (kind === null) {
    return <p className={EMPTY_STATE_CLASS}>{MISSING_PAGE_KIND_UNKNOWN}</p>;
  }

  return <MissingTabFor kind={kind} coveId={entityId} />;
}

function MissingTabFor({ kind, coveId }: Readonly<{ kind: WhisparrEntityKind; coveId: number }>) {
  const [view, changeView] = useMissingUrlState();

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
  const setupReason = useChangeReadiness();
  const canChange = useCanChangeWhisparr();
  const coveLinks = useCanOpenSettings();
  const entityName = `this ${kind}`;
  const page = state.view;
  const provider = page?.providerName ?? THE_METADATA_SOURCE;
  const unmatchedVideos = page?.unmatchedVideos ?? null;

  const loadedPageIds = useMemo(
    () => (page?.cards ?? []).map((card) => card.providerSceneId),
    [page],
  );
  const items = useMemo(() => loadedPageIds.map((id) => ({ id })), [loadedPageIds]);

  // At the hook's preserve-on-items-change default of false, so the selection clears when the
  // page under it changes and a tick always means a scene on screen.
  const { selectedIds, toggle, selectIds, selectNone } = useMultiSelect(items);

  useKeySequence(
    useMemo(
      () => [
        {
          id: "list.select.all",
          keys: "s a",
          surface: "list",
          action: () => {
            selectIds(loadedPageIds);
          },
        },
        {
          id: "list.select.invert",
          keys: "s i",
          surface: "list",
          action: () => {
            selectIds(loadedPageIds.filter((id) => !selectedIds.has(id)));
          },
        },
        { id: "list.select.none", keys: "s n", surface: "list", action: selectNone },
      ],
      [loadedPageIds, selectedIds, selectIds, selectNone],
    ),
  );

  const [cardSize, setCardSize] = useEntityCardSize(CARD_SIZE_ENTITY);
  const filter = findFilterOf(view);
  const onFilterChange = (next: FindFilter) => {
    changeView(viewChangeOf(next));
  };
  const facets = page?.facets;
  const criteria = useMemo(() => criteriaFor(facets ?? [], view.filters), [facets, view.filters]);
  const objectFilter = useMemo(() => objectFilterOf(view.filters), [view.filters]);

  const gap = page === null ? null : catalogueGap(page, state.entity, state.arrival);
  const filtersActive = Object.keys(view.filters).length > 0;
  const searchActive = view.q !== "";
  const gridKind = deriveGridState({
    read: state.read,
    readRefused: state.readRefused,
    view: page,
    filtersActive,
    searchActive,
    entity: state.entity,
    arrival: state.arrival,
  });
  const listIsIncomplete = gap?.cause === "notAsked" || gap?.cause === "adding";
  // Drawn above cards alone. A grid with none states its own reason.
  const listLine =
    page === null || page.cards.length === 0
      ? null
      : state.entity?.scope === "futureScenes"
        ? ONLY_NEW_RELEASES_LISTED
        : shortListLine(gap);

  // With nothing connected, or a caller Cove refuses the list, there is no list to search, refresh,
  // mark or page through, so the grid's sentence stands alone. A refused read after a page landed
  // still holds that page, so the page itself is no guide.
  const gridStandsAlone = gridKind === "noInstanceConnected" || gridKind === "listNotPermitted";
  // An entity Whisparr does not have, and one whose first scenes are still to be added, have nothing
  // to search or mark either. Each says so with the control that adds them.
  const noListYet = gridKind === "entityNotInWhisparr" || gridKind === "statedByTheNotice";

  const showsControls = !gridStandsAlone && !noListYet;

  // The ticks are dropped once the run has finished, not when it starts: while it is under way the
  // cards it covers say so, and a reader who could not see which ones were picked would have no
  // idea what the run was working through.
  const runUnderWay = state.running !== null;
  const runFinished = !runUnderWay && state.bulk.kind === "atRest";
  useEffect(() => {
    if (runFinished) selectNone();
  }, [runFinished, selectNone]);

  const selectionLine = selectionOutcomeLine(state.bulk, state.runRefusals, provider, entityName);

  return (
    <div>
      {gap === null || !listIsIncomplete || gridStandsAlone ? null : (
        <CatalogueNotice
          gap={gap}
          provider={provider}
          entityName={entityName}
          canChange={canChange}
          setupReason={setupReason}
          coveLinks={coveLinks}
          track={track}
          onAdd={() => {
            trackEntity("trackOnly");
          }}
        />
      )}
      {showsControls ? (
        <>
          <div role="toolbar" aria-label={MISSING_TOOLBAR}>
            <DetailListToolbar
              filter={filter}
              onFilterChange={onFilterChange}
              totalCount={page?.catalogueSize ?? 0}
              sortOptions={SORT_OPTIONS}
              showSearch
              cardSizeEntityType={CARD_SIZE_ENTITY}
              zoomLevel={cardSize}
              onZoomChange={setCardSize}
              criteriaDefinitions={criteria}
              objectFilter={objectFilter}
              onObjectFilterChange={(next) => {
                changeView({ filters: filtersOf(next), page: 1 });
              }}
              showPagingControls={false}
              selectedCount={selectedIds.size}
              selectAllLabel={SELECT_SHOWN}
              onSelectAll={() => {
                selectIds(loadedPageIds);
              }}
              onSelectNone={selectNone}
              selectionActions={
                <MissingSelectionActions
                  selectedCount={selectedIds.size}
                  outcome={state.bulk}
                  runUnderWay={runUnderWay}
                  onSend={(verb) => {
                    pressSelection(verb, [...selectedIds]);
                  }}
                  setupReason={setupReason}
                />
              }
            />
          </div>
          <OutcomeLine
            kind="error"
            sentence={selectionLine}
            coveLinks={coveLinks}
            className={selectionLine === null ? undefined : "mb-2"}
          />
          {/* The empty first cell keeps the page numbers centred on the page, not on the space the
              controls leave. */}
          <div className="mb-4 flex min-h-9 flex-wrap items-center justify-center gap-2 lg:flex-nowrap">
            <div className="hidden lg:block lg:flex-1 lg:basis-0" aria-hidden="true" />
            <DetailListPagination
              filter={filter}
              onFilterChange={onFilterChange}
              totalCount={page?.catalogueSize ?? 0}
              className="flex flex-wrap items-center justify-center gap-1"
              ariaLabel={MISSING_PAGES_ABOVE}
            />
            <div className="flex w-full sm:justify-end lg:w-auto lg:flex-1 lg:basis-0">
              <MissingListActions
                onRefresh={refresh}
                onMonitorAll={() => {
                  markAll("monitor");
                }}
                onUnmonitorAll={() => {
                  markAll("unmonitor");
                }}
                kind={kind}
                catalogue={page ?? undefined}
                pageIsOutgoing={state.pageIsOutgoing}
                provider={provider}
                read={state.read}
                setupReason={setupReason}
                runUnderWay={runUnderWay}
              />
            </div>
          </div>
        </>
      ) : null}
      {/* Stated once for the tab. Each control it disables carries it too, off screen. */}
      {setupReason === null || gridStandsAlone ? null : (
        <div className="mb-3">
          <RefusalNotice reason={setupReason} coveLinks={coveLinks} />
        </div>
      )}
      {listLine === null || gridStandsAlone ? null : (
        <p role="status" aria-live="polite" className="mb-3 text-sm text-secondary">
          {fillNames(listLine, provider, entityName)}
        </p>
      )}
      {unmatchedVideos === null || gridStandsAlone ? null : (
        <p className="mb-3 text-sm text-secondary">
          {fillNames(unmatchedVideosLine(unmatchedVideos), provider, entityName)}{" "}
          <InAppLink href={unmatchedVideosAddress(unmatchedVideos)}>
            {showUnmatchedVideos(unmatchedVideos.count)}
          </InAppLink>
        </p>
      )}
      {gridKind === "statedByTheNotice" ? null : (
        <MissingGrid
          read={state.read}
          view={page}
          kind={gridKind}
          gap={gap}
          surroundings={{
            provider,
            entityName,
            coveLinks,
            add: {
              onAdd: (anchor) => {
                setChoosingAt(anchor);
                readEntryOffer();
              },
              inFlight: track.kind === "inFlight",
              offerReading: entryOffer.kind === "reading",
              setupReason,
              refusal:
                track.kind === "refused"
                  ? fillNames(TRACK_REFUSAL[track.outcome], provider, entityName)
                  : null,
            },
            onClearFilters: filtersActive
              ? () => {
                  changeView({ filters: {} });
                }
              : null,
            onClearSearch: searchActive
              ? () => {
                  changeView({ q: "" });
                }
              : null,
          }}
          cards={{
            minWidth: `${String(getEntityCardMinWidthPx(CARD_SIZE_ENTITY, cardSize))}px`,
            selected: selectedIds,
            selecting: selectedIds.size > 0,
            onToggleSelect: toggle,
            actions: state.cardActions,
            running: state.running,
            narrowing: view,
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
      )}
      {/* The panel opens once the offer has answered, so its rows are never a guess. A read that
          did not arrive opens it on the reason instead of leaving the press with no result. */}
      {choosingAt === null ||
      entryOffer.kind === "unread" ||
      entryOffer.kind === "reading" ? null : (
        <MissingEntryDialog
          kind={kind}
          anchor={choosingAt}
          coveLinks={coveLinks}
          choice={
            entryOffer.kind === "read"
              ? missingEntryChoice(entryOffer.offer, provider, entityName)
              : OFFER_NOT_READ
          }
          onChoose={(mode) => {
            setChoosingAt(null);
            if (mode !== null) trackEntity(mode);
          }}
        />
      )}
      {showsControls ? (
        <DetailListPagination
          filter={filter}
          onFilterChange={onFilterChange}
          totalCount={page?.catalogueSize ?? 0}
          ariaLabel={MISSING_PAGES}
        />
      ) : null}
    </div>
  );
}
