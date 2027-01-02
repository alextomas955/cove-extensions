/**
 * Cove passes a tab only the entity id and a navigate callback, so each page type has a component
 * of its own. Cove mounts the page anew for each entity, and the tab picks up a run it left.
 */
import { useEffect, useReducer, useRef, useState } from "react";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { Info } from "lucide-react";

import {
  whisparrSyncCountWaitingOptions,
  type MissingUnmatchedVideos,
  type WhisparrEntityKind,
} from "../wire";
import { connectionSentence, pausedIn, sourceIn } from "../common/lib/setupState";
import { useAccess } from "../common/lib/useAccess";
import { useSetup } from "../common/lib/useSetup";
import {
  CHANGE_NEEDS_USE_PERMISSION,
  REVIEW,
  searchWhilePaused,
  sourceName,
  WAITING_HREF,
} from "../common/ui/copy";
import type { Outcome } from "../common/ui/OutcomeLine";
import { CoveLinksContext, InAppLink } from "../common/ui/PlaceSentence";
import { ReleasesDialog } from "../common/ui/ReleasesDialog";
import { RefusalNotice } from "../common/ui/RefusalNotice";
import { catalogueGap } from "./catalogueGap";
import { CatalogueNotice } from "./CatalogueNotice";
import {
  inAllOfWhisparr,
  showUnmatchedVideos,
  THE_DOWNLOADS,
  THIS_STUDIO_ONLY,
  unmatchedVideosLine,
  WHISPARR_NOT_REACHED_OLDER_LIST,
} from "./missingCopy";
import { MissingEntryDialog } from "./MissingEntryDialog";
import { addFailure } from "./missingEntry";
import { MissingGrid } from "./MissingGrid";
import { MissingList } from "./MissingList";
import { MissingListActions } from "./MissingListActions";
import { showsExcludedScenes } from "./missingFindFilter";
import { afterEvent, NO_PRESSES, sceneToReport } from "./missingPresses";
import { runningOf, runOutcome, startedNothing } from "./missingRun";
import {
  gridAnswer,
  layoutFor,
  listNotReadSentence,
  lookOf,
  reasonSentence,
  type GridAnswer,
  type MissingLayout,
} from "./gridAnswer";
import type { ReleaseChoice } from "./releaseChoice";
import { StatedReason } from "./StatedReason";
import { useCardPresses } from "./useCardPresses";
import { useEntryAdd } from "./useEntryAdd";
import { useMarkPagesStale, useMissingPage } from "./useMissingPage";
import { missingRuns, useMissingRun } from "./useMissingRun";
import { useIncludesSubStudios, useMissingUrlState } from "./useMissingUrlState";
import { useTicks } from "./useTicks";

export function WhisparrStudioMissingTab({ entityId }: Readonly<{ entityId: number }>) {
  return <MissingTab kind="studio" coveId={entityId} />;
}

export function WhisparrPerformerMissingTab({ entityId }: Readonly<{ entityId: number }>) {
  return <MissingTab kind="performer" coveId={entityId} />;
}

function MissingTab({ kind, coveId }: Readonly<{ kind: WhisparrEntityKind; coveId: number }>) {
  const [view, changeView] = useMissingUrlState();
  const includesSubStudios = useIncludesSubStudios();
  const queryClient = useQueryClient();
  const [presses, dispatch] = useReducer(afterEvent, NO_PRESSES, (none) => ({
    ...none,
    run: missingRuns.left(queryClient, [kind, coveId]) ?? none.run,
  }));

  const { run, send } = useMissingRun(kind, coveId, presses.run, dispatch);
  const running = runningOf(presses.run, run);
  const held = running !== null || startedNothing(presses.run);
  const list = useMissingPage(kind, coveId, view, presses, held, dispatch);
  const { pressCard, pressCardAnyway, removeDownloads } = useCardPresses(kind, coveId, dispatch);
  const markPagesStale = useMarkPagesStale(kind, coveId);
  const [choosing, setChoosing] = useState<ReleaseChoice | null>(null);
  const entryAdd = useEntryAdd(kind, coveId, dispatch);
  /** Null while the panel is closed. */
  const [choosingAt, setChoosingAt] = useState<HTMLElement | null>(null);

  const { state: setup, query: setupQuery } = useSetup();
  const downloadsPaused = pausedIn(setup);
  const { canChange, canConfigure, canOpenSettings, canResume } = useAccess();
  const canReviewDownloads = canOpenSettings && canConfigure;
  // No setup change lifts a missing permission, so it is stated first.
  const setupReason = canChange ? setup.sentence : CHANGE_NEEDS_USE_PERMISSION;
  const checkingSetup = setup.kind === "checking";
  const whisparrIsDown = setup.kind === "failed" && setup.reason === "unreachable";

  const { page } = list;
  const names = {
    provider: page?.providerName ?? sourceName(null),
    kind,
    entity: `this ${kind}`,
  };
  // Of all of Whisparr, so a tab whose own scenes all go on does not state it.
  const { data: waiting } = useQuery({
    ...whisparrSyncCountWaitingOptions(),
    enabled:
      page?.cards.some(({ downloads }) => downloads.some((download) => download.needsADecision)) ===
      true,
  });
  const stuck = waiting?.downloads ?? 0;
  const ranTo = runOutcome(presses.run, run);
  const outcome: Outcome | null = presses.searchHeldBack
    ? { mark: "problem", sentence: searchWhilePaused(canResume) }
    : ranTo;
  // A search that a pause held back started no run, so the ticks outlast its line.
  const ticks = useTicks(page, view, running === null && ranTo === null);
  const showsExcluded = showsExcludedScenes(view.filters);
  const adding = entryAdd.press.kind === "inFlight";
  const addFailed = addFailure(entryAdd.press, {
    kind,
    source: list.entity?.source ?? null,
    names,
    refusalIsStated: setupReason !== null,
  });

  const gap = page === null ? null : catalogueGap(page, list.entity, presses.arrival);
  const filtersActive = Object.keys(view.filters).length > 0;
  const searchActive = view.q !== "";
  const answer = gridAnswer({
    read: list.read,
    readRefused: list.readRefused,
    whisparrIsDown,
    view: page,
    filtersActive,
    searchActive,
    entity: list.entity,
    arrival: presses.arrival,
  });
  const layout = layoutFor(answer);
  const listNotRead = listNotReadSentence(answer, names);
  const refreshButton = useRefreshFocus(layout === "list");

  const toolbar = (
    <MissingListActions
      refreshRef={refreshButton.ref}
      onRefresh={() => {
        refreshButton.pressed();
        list.refresh();
      }}
      onMarkAll={(verb) =>
        send({ kind: "everything", verb, narrowing: { q: view.q, filters: view.filters } })
      }
      list={list}
      provider={names.provider}
      showsExcluded={showsExcluded}
      checkingSetup={checkingSetup}
      setupReason={setupReason}
      running={running}
    />
  );

  const stated =
    answer === null || answer.kind === "statedByTheNotice" ? null : (
      <StatedReason
        kind={answer.kind}
        sentence={
          (answer.kind === "noInstanceConnected" ? connectionSentence(setup) : null) ??
          reasonSentence(answer, names)
        }
        filtersActive={filtersActive}
        searchActive={searchActive}
        onClearFilters={() => changeView({ filters: {} })}
        onClearSearch={() => changeView({ q: "" })}
        add={{
          onAdd: (anchor) => {
            setChoosingAt(anchor);
            entryAdd.clear();
          },
          inFlight: adding,
          failure: addFailed,
        }}
        setupReason={setupReason}
      />
    );

  const content = (
    <>
      {page?.unmatchedVideos != null && layout !== "reasonAlone" && (
        <UnmatchedVideosLine videos={page.unmatchedVideos} provider={names.provider} />
      )}
      {kind === "studio" && includesSubStudios && layout === "list" && (
        <p className="mb-3 text-sm text-secondary">{THIS_STUDIO_ONLY}</p>
      )}
      {stated}
      {!standsAlone(answer) && (
        <MissingGrid
          cards={page?.cards ?? []}
          provider={names.provider}
          ticks={ticks}
          presses={presses.cards}
          running={running}
          narrowing={view}
          onPress={pressCard}
          onPressAnyway={pressCardAnyway}
          onRemoveDownloads={removeDownloads}
          releasesOf={{ kind, coveId }}
          onChooseRelease={(card, returnFocusTo) => setChoosing({ card, returnFocusTo })}
          canResume={canResume}
          canReviewDownloads={canReviewDownloads}
          setupReason={setupReason}
        />
      )}
    </>
  );

  // Cove's toolbar has the same margin, so both start at one line.
  const noticeMargin = layout === "list" ? "mx-1" : undefined;

  return (
    <CoveLinksContext value={canOpenSettings}>
      <div>
        {layout !== "reasonAlone" && (
          <div className={noticeMargin}>
            <ListNotices
              notices={noticesFor({
                answer,
                hasPage: page !== null,
                layout,
                whisparrIsDown,
                canChange,
                // The setup is not at fault yet. Refresh turns meanwhile, and the held buttons say why.
                setupReason: canChange && checkingSetup ? null : setupReason,
              })}
              listNotRead={listNotRead}
            />
            {stuck > 0 && <StuckDownloadsLine count={stuck} canReview={canReviewDownloads} />}
            {(gap?.cause === "notAsked" || gap?.cause === "adding") && (
              <CatalogueNotice
                gap={gap}
                entityName={names.entity}
                canChange={canChange}
                setupReason={setupReason}
                inFlight={adding}
                failure={addFailed}
                onAdd={() => entryAdd.add("trackOnly")}
              />
            )}
          </div>
        )}
        {layout === "list" ? (
          <MissingList
            list={list}
            provider={names.provider}
            entityName={names.entity}
            gap={gap}
            notRead={listNotRead}
            view={view}
            onChangeView={changeView}
            ticks={ticks}
            running={running}
            outcome={outcome}
            left={sceneToReport(presses.left, page, showsExcluded)}
            onSend={send}
            downloadsPaused={downloadsPaused}
            onSearchPressed={() => {
              dispatch({ type: "searchPressed", heldBack: downloadsPaused });
              // The pause can be over since this page read it. The next press then asks.
              if (downloadsPaused) void setupQuery.refetch();
            }}
            toolbar={toolbar}
            setupReason={setupReason}
          >
            {content}
          </MissingList>
        ) : (
          <>
            {layout === "refreshOnly" && <div className="mb-4 flex justify-end">{toolbar}</div>}
            {content}
          </>
        )}
        {choosingAt !== null && (
          <MissingEntryDialog
            kind={kind}
            coveId={coveId}
            source={sourceIn(setup)}
            downloadsPaused={downloadsPaused}
            anchor={choosingAt}
            onChoose={(mode) => {
              setChoosingAt(null);
              if (mode !== null) entryAdd.add(mode);
            }}
          />
        )}
        {choosing !== null && (
          <ReleasesDialog
            place={{ on: "card", kind, coveId, providerSceneId: choosing.card.providerSceneId }}
            onPage={{
              title: choosing.card.title,
              studio: choosing.card.studioName,
              releasedOn: choosing.card.releaseDate,
              performers: choosing.card.performers.map(({ name }) => name),
              coverUrl: choosing.card.coverUrl,
              url: choosing.card.sceneUrl,
            }}
            provider={names.provider}
            canResume={canResume}
            onSent={() => {
              markPagesStale();
              dispatch({ type: "searchSent", at: Date.now() });
            }}
            onSceneChanged={markPagesStale}
            onClose={() => setChoosing(null)}
            returnFocusTo={choosing.returnFocusTo}
          />
        )}
      </div>
    </CoveLinksContext>
  );
}

function standsAlone(answer: GridAnswer): boolean {
  return (
    answer !== null && (answer.kind === "statedByTheNotice" || lookOf(answer.kind).replacesTheGrid)
  );
}

function noticesFor({
  answer,
  hasPage,
  layout,
  whisparrIsDown,
  canChange,
  setupReason,
}: {
  readonly answer: GridAnswer;
  readonly hasPage: boolean;
  readonly layout: MissingLayout;
  readonly whisparrIsDown: boolean;
  readonly canChange: boolean;
  readonly setupReason: string | null;
}): string[] {
  const showsOlderList = whisparrIsDown && hasPage && layout === "list";
  // Where the panel in place of the list says that Whisparr is down, nothing else says it.
  const whisparrIsStated = showsOlderList || answer?.kind === "whisparrNotReached";
  return [
    canChange && whisparrIsStated ? null : setupReason,
    showsOlderList ? WHISPARR_NOT_REACHED_OLDER_LIST : null,
  ].filter((notice) => notice !== null);
}

function ListNotices({
  notices,
  listNotRead,
}: Readonly<{ notices: readonly string[]; listNotRead: string | null }>) {
  return (
    <>
      {/* Stated once for the tab. A disabled control carries it off screen. */}
      {notices.map((notice) => (
        <div key={notice} className="mb-3">
          <RefusalNotice reason={notice} size="sm" />
        </div>
      ))}
      {/* Cove's own panel for a failed list takes no sentence of ours. */}
      {listNotRead !== null && (
        <p role="alert" className="mb-3 text-sm text-secondary">
          {listNotRead}
        </p>
      )}
    </>
  );
}

function StuckDownloadsLine({ count, canReview }: Readonly<{ count: number; canReview: boolean }>) {
  return (
    <p className="mb-3 flex items-start gap-2 text-sm text-secondary">
      <Info className="mt-0.5 h-4 w-4 shrink-0" aria-hidden="true" />
      <span>
        {inAllOfWhisparr(count)}{" "}
        {canReview && (
          <InAppLink href={WAITING_HREF}>
            {REVIEW}
            <span className="sr-only"> {THE_DOWNLOADS}</span>
          </InAppLink>
        )}
      </span>
    </p>
  );
}

function UnmatchedVideosLine({
  videos,
  provider,
}: Readonly<{ videos: MissingUnmatchedVideos; provider: string }>) {
  const link = showUnmatchedVideos(videos.count);
  const [before, after] = unmatchedVideosLine(videos, provider).split(link);
  return (
    <p className="mb-3 text-sm text-secondary">
      {before}
      <InAppLink href={unmatchedVideosAddress(videos)}>{link}</InAppLink>
      {after}
    </p>
  );
}

/**
 * The entity's Videos tab, narrowed to the videos with no ID from the source. Alone, Cove's
 * endpoint criterion compares by substring, so the domain covers every spelling of the source's
 * address.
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

/**
 * Refresh stands in Cove's list page where there is a list and on its own where there is none, so a
 * read that changes which removes the pressed button.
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
