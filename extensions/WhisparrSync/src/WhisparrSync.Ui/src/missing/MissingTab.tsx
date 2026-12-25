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
  ADD_TO_WHISPARR_NOT_CONFIRMED,
  catalogueCanStillGrow,
  catalogueStoppedShort,
  ENTRY_OFFER_NOT_READ,
  MISSING_PAGE_KIND_UNKNOWN,
  MISSING_PAGES,
  NO_AGREED_ROOT_FOR_THIS_ENTITY,
  NO_PROVIDER_ID_FOR_ENTITY,
  ONLY_NEW_RELEASES_LISTED,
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
import { DetailListPagination, useMultiSelect } from "@cove/runtime/components";
import {
  useCanChangeWhisparr,
  useCanOpenSettings,
  useChangeReadiness,
} from "../common/lib/useSetupReadiness";
import { InAppLink } from "../common/ui/PlaceSentence";
import { RefusalNotice } from "../common/ui/RefusalNotice";
import { EMPTY_STATE_CLASS } from "../common/ui/textRoles";
import { CatalogueNotice } from "./CatalogueNotice";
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

  const onSelect = useCallback(
    (ids: readonly string[]) => {
      selectIds([...ids]);
    },
    [selectIds],
  );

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

  // The last page's only scene left the list, or the address named a page the list no longer has.
  const lastPageInstead =
    page !== null && page.cards.length === 0 && page.catalogueSize > 0 && view.page > page.lastPage
      ? page.lastPage
      : null;
  useEffect(() => {
    if (lastPageInstead !== null) setView({ ...view, page: lastPageInstead });
  }, [lastPageInstead, view, setView]);

  // With nothing connected, or a caller Cove refuses the list, there is no list to search, refresh,
  // mark or page through, so the grid's sentence stands alone. A refused read after a page landed
  // still holds that page, so the page itself is no guide.
  const gridStandsAlone = gridKind === "noInstanceConnected" || gridKind === "listNotPermitted";
  // An entity Whisparr does not have, and one whose first scenes are still to be added, have nothing
  // to search or mark either. Each says so with the control that adds them.
  const noListYet = gridKind === "entityNotInWhisparr" || gridKind === "statedByTheNotice";

  // The ticks are dropped once the run has finished, not when it starts: while it is under way the
  // cards it covers say so, and a reader who could not see which ones were picked would have no
  // idea what the run was working through.
  const runUnderWay = state.running !== null;
  const runFinished = !runUnderWay && state.bulk.kind === "atRest";
  useEffect(() => {
    if (runFinished) selectNone();
  }, [runFinished, selectNone]);

  return (
    <div className="mx-auto max-w-7xl px-4">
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
      {gridStandsAlone || noListYet ? null : (
        <>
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
            kind={kind}
            catalogue={page ?? undefined}
            pageIsOutgoing={state.pageIsOutgoing}
            listIsIncomplete={listIsIncomplete}
            provider={provider}
            read={state.read}
            setupReason={setupReason}
            runUnderWay={runUnderWay}
          />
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
            coveLinks={coveLinks}
          />
        </>
      )}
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
            entityKind: kind,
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
                  setView({ ...view, filters: {} });
                }
              : null,
            onClearSearch: searchActive
              ? () => {
                  setView({ ...view, q: "" });
                }
              : null,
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
      {page === null || gridStandsAlone || noListYet ? null : (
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
