/**
 * The catalogue tab, registered once and mounted on all three entity page types.
 *
 * The host passes an entity id and a navigate callback and nothing else, so the kind is read from
 * the address. A route this tab does not recognise states that rather than guessing a kind.
 *
 * Every visual is a host-emitted utility class, because an extension CSS bundle is page-global
 * and would leak onto every host page.
 */
import { useEffect, useMemo, useRef, useState } from "react";
import type { StatusKind } from "@cove-extensions/ui-shared";

import {
  ADD_TO_WHISPARR_DID_NOT_TAKE,
  ADD_TO_WHISPARR_NOT_CONFIRMED,
  catalogueCanStillGrow,
  catalogueStoppedShort,
  CHANGE_NEEDS_CONFIGURE_PERMISSION,
  CHOSEN_QUALITY_PROFILE_GONE,
  ENTRY_OFFER_NOT_READ,
  fillRefusal,
  MISSING_PAGE_KIND_UNKNOWN,
  MISSING_SEARCH,
  MISSING_TITLE,
  NO_AGREED_ROOT_FOR_THIS_ENTITY,
  NO_PROVIDER_ID_FOR_ENTITY,
  NO_ROOT_FOLDER_FOR_THE_PATH,
  ONLY_NEW_RELEASES_LISTED,
  SELECT_SHOWN,
  showUnmatchedVideos,
  THE_METADATA_SOURCE,
  unmatchedVideosLine,
  WHISPARR_HOLDS_NO_ADD_DEFAULTS,
} from "../common/ui/copy";
import { catalogueGap, type CatalogueGap, type EntityCatalogueReading } from "./missingIngestLogic";
import { MissingEntryDialog } from "./MissingEntryDialog";
import { missingEntryChoice, type MissingEntryChoice } from "./missingEntryLogic";
import { deriveGridState, fillNames, layoutFor, listNotReadSentence } from "./missingStatesLogic";
import { selectionReport } from "./missingSelectionLogic";
import type {
  MissingPageView,
  MissingTrackOutcome,
  MissingUnmatchedVideos,
  WhisparrEntityKind,
} from "../wire";
import type { RunReport } from "../common/lib/runReport";
import { readEntityKind } from "./entityKindLogic";
import { ListPage, useMultiSelect, type FindFilter } from "@cove/runtime/components";
import { useAccess } from "../common/lib/useAccess";
import { useSetup } from "../common/lib/useSetup";
import { OutcomeLine } from "../common/ui/OutcomeLine";
import { InAppLink } from "../common/ui/PlaceSentence";
import { RefusalNotice } from "../common/ui/RefusalNotice";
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
import { useMissing, type EntryOfferState, type MissingState, type TrackState } from "./useMissing";
import { MAX_PER_PAGE, type MissingView } from "./missingUrlLogic";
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
  noRootFolderInThisLibraryPath: NO_ROOT_FOLDER_FOR_THE_PATH,
  chosenQualityProfileGone: CHOSEN_QUALITY_PROFILE_GONE,
  refused: ADD_TO_WHISPARR_DID_NOT_TAKE,
  notStarted: ADD_TO_WHISPARR_DID_NOT_TAKE,
  notConfirmed: ADD_TO_WHISPARR_NOT_CONFIRMED,
};

// Red is for a refused press or a failed run only.
const REPORT_KIND: Record<RunReport["tone"], StatusKind> = {
  failed: "error",
  problem: "warning",
  info: "muted",
};

// Null until the read of the offer has answered, so the panel's rows are never a guess. A read that
// did not arrive opens the panel on the reason instead of leaving the press with no result.
function entryChoiceOf(
  offer: EntryOfferState,
  provider: string,
  entityName: string,
): MissingEntryChoice | null {
  switch (offer.kind) {
    case "unread":
    case "reading":
      return null;
    case "read":
      return missingEntryChoice(offer.offer, provider, entityName);
    case "failed":
      return OFFER_NOT_READ;
  }
}

function addRefusal(track: TrackState, provider: string, entityName: string): string | null {
  return track.kind === "refused"
    ? fillRefusal(fillNames(TRACK_REFUSAL[track.outcome], provider, entityName), track)
    : null;
}

/**
 * The sentence above the cards of a list that does not cover every scene, or null. A grid with no
 * cards states its own reason.
 */
function lineAboveList(
  page: MissingPageView | null,
  entity: EntityCatalogueReading | undefined,
  gap: CatalogueGap | null,
): string | null {
  if (page === null || page.cards.length === 0) return null;
  return entity?.scope === "futureScenes" ? ONLY_NEW_RELEASES_LISTED : shortListLine(gap);
}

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
    return (
      <p className="rounded-xl border border-dashed border-border p-4 text-sm text-secondary">
        {MISSING_PAGE_KIND_UNKNOWN}
      </p>
    );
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
  const [choosingAt, setChoosingAt] = useState<HTMLElement | null>(null);
  const setup = useSetup().state;
  const { canChange, canOpenSettings: coveLinks } = useAccess();
  // No setup change lifts a missing permission, so it is stated first.
  const setupReason = canChange ? setup.sentence : CHANGE_NEEDS_CONFIGURE_PERMISSION;
  const entityName = `this ${kind}`;
  const page = state.view;
  const provider = page?.providerName ?? THE_METADATA_SOURCE;
  const unmatchedVideos = page?.unmatchedVideos ?? null;

  const { loadedPageIds, selectedIds, toggle, selectIds, selectNone } = useTicks(state);

  const filter = findFilterOf(view);
  const onFilterChange = (next: FindFilter) => {
    changeView(viewChangeOf(next));
  };
  const facets = page?.facets;
  const criteria = useMemo(() => criteriaFor(facets ?? [], view.filters), [facets, view.filters]);
  const objectFilter = useMemo(() => objectFilterOf(view.filters), [view.filters]);

  const countNotRead = useCountNotRead(view, page !== null, state.pageIsOutgoing);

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
  const layout = layoutFor(gridKind);
  const showsList = layout === "list";
  const listLine = lineAboveList(page, state.entity, gap);
  const listNotRead = listNotReadSentence(gridKind);
  const runUnderWay = state.running !== null;

  // Cove keeps the selection bar in view wherever the page is scrolled, so the answer to its buttons
  // stands in it. With nothing selected there is no bar, and the answer stands above the cards.
  const report = selectionReport(state.bulk, state.runReport, provider, entityName);
  const reportKind = report === null ? "muted" : REPORT_KIND[report.tone];
  const reportLine = report?.line ?? null;
  const lineAboveCards = selectedIds.size === 0 ? reportLine : null;

  const refreshButton = useRefreshFocus(showsList);

  const listActions = (
    <MissingListActions
      refreshRef={refreshButton.ref}
      onRefresh={() => {
        refreshButton.pressed();
        refresh();
      }}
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
  );

  const clearing = (active: boolean, change: Partial<MissingView>) =>
    active
      ? () => {
          changeView(change);
        }
      : null;

  const grid =
    gridKind === "statedByTheNotice" ? null : (
      <MissingGrid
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
            refusal: addRefusal(track, provider, entityName),
          },
          onClearFilters: clearing(filtersActive, { filters: {} }),
          onClearSearch: clearing(searchActive, { q: "" }),
        }}
        cards={{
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
    );

  const entryChoice = entryChoiceOf(entryOffer, provider, entityName);
  const entryPanel = choosingAt !== null && entryChoice !== null && (
    <MissingEntryDialog
      // The layouts draw this at different places among their children. The key keeps an open
      // confirmation when a read changes the layout.
      key="entryPanel"
      kind={kind}
      anchor={choosingAt}
      coveLinks={coveLinks}
      choice={entryChoice}
      onChoose={(mode) => {
        setChoosingAt(null);
        if (mode !== null) trackEntity(mode);
      }}
    />
  );

  if (layout === "reasonAlone") {
    return (
      <div>
        {grid}
        {entryPanel}
      </div>
    );
  }

  const unmatchedLine = unmatchedVideos !== null && (
    <p className="mb-3 text-sm text-secondary">
      {fillNames(unmatchedVideosLine(unmatchedVideos), provider, entityName)}{" "}
      <InAppLink href={unmatchedVideosAddress(unmatchedVideos)}>
        {showUnmatchedVideos(unmatchedVideos.count)}
      </InAppLink>
    </p>
  );

  return (
    <div>
      {(gap?.cause === "notAsked" || gap?.cause === "adding") && (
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
      {/* Stated once for the tab. Each control it disables carries it too, off screen. */}
      {setupReason !== null && (
        <div className="mb-3">
          <RefusalNotice reason={setupReason} coveLinks={coveLinks} />
        </div>
      )}
      {/* Cove's own panel for a failed list takes no sentence of ours, so the cause is stated here. */}
      {listNotRead !== null && (
        <p role="alert" className="mb-3 text-sm text-secondary">
          {fillNames(listNotRead, provider, entityName)}
        </p>
      )}
      {showsList ? (
        <ListPage
          // Cove's list page keeps the last cards while it loads, and must not keep another entity's.
          key={`${kind}/${String(coveId)}`}
          title={MISSING_TITLE}
          manageDocumentTitle={false}
          searchPlaceholder={MISSING_SEARCH}
          filter={filter}
          onFilterChange={onFilterChange}
          totalCount={page?.catalogueSize ?? 0}
          isLoading={page === null && listNotRead === null}
          // The first hides the count. The second holds the page numbers, which are worked out from it.
          summaryLoading={countNotRead}
          totalCountPending={countNotRead}
          error={listNotRead === null ? null : new Error(listNotRead)}
          onRetry={refresh}
          sortOptions={SORT_OPTIONS}
          criteriaDefinitions={criteria}
          objectFilter={objectFilter}
          onObjectFilterChange={(next) => {
            changeView({ filters: filtersOf(next), page: 1 });
          }}
          maxPageSize={MAX_PER_PAGE}
          cardSizeEntityType={CARD_SIZE_ENTITY}
          displayMode="grid"
          selectedIds={selectedIds}
          selectAllLabel={SELECT_SHOWN}
          onSelectAll={() => {
            selectIds(loadedPageIds);
          }}
          onInvertSelection={() => {
            selectIds(loadedPageIds.filter((id) => !selectedIds.has(id)));
          }}
          onSelectNone={selectNone}
          selectionMetadata={
            <OutcomeLine kind={reportKind} sentence={reportLine} coveLinks={coveLinks} />
          }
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
          renderOperations={() => listActions}
        >
          <OutcomeLine
            kind={reportKind}
            sentence={lineAboveCards}
            coveLinks={coveLinks}
            className={lineAboveCards === null ? undefined : "mb-2"}
          />
          {listLine !== null && (
            <p role="status" aria-live="polite" className="mb-3 text-sm text-secondary">
              {fillNames(listLine, provider, entityName)}
            </p>
          )}
          {unmatchedLine}
          {grid}
        </ListPage>
      ) : (
        <>
          {layout === "refreshOnly" && <div className="mb-4 flex justify-end">{listActions}</div>}
          {unmatchedLine}
          {grid}
        </>
      )}
      {entryPanel}
    </div>
  );
}

function useTicks({
  view: page,
  running,
  bulk,
  runReport,
}: Pick<MissingState, "view" | "running" | "bulk" | "runReport">) {
  const loadedPageIds = useMemo(
    () => (page?.cards ?? []).map((card) => card.providerSceneId),
    [page],
  );
  const items = useMemo(() => loadedPageIds.map((id) => ({ id })), [loadedPageIds]);

  // At the hook's preserve-on-items-change default of false, so the selection clears when the
  // page under it changes and a tick always means a scene on screen.
  const { selectedIds, toggle, selectIds, selectNone } = useMultiSelect(items);

  // The ticks are dropped once the run has finished, not when it starts: while it is under way the
  // cards it covers say so, and a reader who could not see which ones were picked would have no
  // idea what the run was working through. A search, a run that left a scene unchanged, and one whose
  // end is not known keep them, because the selection bar says so.
  const runTookAll = running === null && bulk.kind === "atRest" && runReport === null;
  useEffect(() => {
    if (runTookAll) selectNone();
  }, [runTookAll, selectNone]);

  return { loadedPageIds, selectedIds, toggle, selectIds, selectNone };
}

/**
 * Whether the count on screen is of another list. A page turn, a sort and a page size keep the list,
 * so the count of the page on screen still holds. Another search or filter is another list, and its
 * count is not read yet.
 */
function useCountNotRead(view: MissingView, pageLanded: boolean, pageIsOutgoing: boolean): boolean {
  const narrowing = JSON.stringify([view.q, view.filters]);
  const [counted, setCounted] = useState(narrowing);
  const another = counted !== narrowing;
  if (pageLanded && !pageIsOutgoing && another) setCounted(narrowing);
  return pageIsOutgoing && another;
}

/**
 * Keeps focus on Refresh. It stands in Cove's list page where there is a list and on its own where
 * there is none, so a read that changes which removes the pressed button and drops the focus it held.
 */
function useRefreshFocus(showsList: boolean) {
  const button = useRef<HTMLButtonElement>(null);
  const pressed = useRef<HTMLButtonElement>(null);
  useEffect(() => {
    if (pressed.current?.isConnected === false && document.activeElement === document.body) {
      button.current?.focus();
    }
    pressed.current = null;
  }, [showsList]);
  return {
    ref: button,
    pressed: () => {
      pressed.current = button.current;
    },
  };
}
