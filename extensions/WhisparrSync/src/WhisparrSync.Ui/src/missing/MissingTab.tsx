/**
 * The catalogue tab of a studio's page and of a performer's page. The host passes a tab only the
 * entity id and a navigate callback, so each page type has a component of its own.
 *
 * Cove mounts either page anew for each entity, so nothing under the tab outlives the entity it was
 * read or pressed for. A run goes on, so the tab picks up the one it left.
 *
 * Every visual is a host-emitted utility class, because an extension CSS bundle is page-global
 * and would leak onto every host page.
 */
import { useEffect, useReducer, useRef, useState } from "react";
import { useQueryClient } from "@tanstack/react-query";

import type { MissingUnmatchedVideos, WhisparrEntityKind } from "../wire";
import { useAccess } from "../common/lib/useAccess";
import { useSetup } from "../common/lib/useSetup";
import { CHANGE_NEEDS_CONFIGURE_PERMISSION } from "../common/ui/copy";
import { CoveLinksContext, InAppLink } from "../common/ui/PlaceSentence";
import { RefusalNotice } from "../common/ui/RefusalNotice";
import { catalogueGap } from "./catalogueGapLogic";
import { CatalogueNotice } from "./CatalogueNotice";
import { showUnmatchedVideos, THE_METADATA_SOURCE, unmatchedVideosLine } from "./missingCopy";
import { MissingEntryDialog } from "./MissingEntryDialog";
import { addFailure } from "./missingEntryLogic";
import { MissingGrid } from "./MissingGrid";
import { MissingList } from "./MissingList";
import { MissingListActions } from "./MissingListActions";
import { afterEvent, NO_PRESSES } from "./missingPressLogic";
import { runningOf, runOutcome, startedNothing } from "./missingRunLogic";
import {
  gridAnswer,
  layoutFor,
  listNotReadSentence,
  lookOf,
  reasonSentence,
} from "./missingStatesLogic";
import { StatedReason } from "./StatedReason";
import { useCardPresses } from "./useCardPresses";
import { useEntryAdd } from "./useEntryAdd";
import { useMissingPage } from "./useMissingPage";
import { missingRuns, useMissingRun } from "./useMissingRun";
import { useMissingUrlState } from "./useMissingUrlState";
import { useTicks } from "./useTicks";

export function WhisparrStudioMissingTab({ entityId }: Readonly<{ entityId: number }>) {
  return <MissingTab kind="studio" coveId={entityId} />;
}

export function WhisparrPerformerMissingTab({ entityId }: Readonly<{ entityId: number }>) {
  return <MissingTab kind="performer" coveId={entityId} />;
}

function MissingTab({ kind, coveId }: Readonly<{ kind: WhisparrEntityKind; coveId: number }>) {
  const [view, changeView] = useMissingUrlState();
  const queryClient = useQueryClient();
  const [presses, dispatch] = useReducer(afterEvent, NO_PRESSES, (none) => ({
    ...none,
    run: missingRuns.left(queryClient, [kind, coveId]) ?? none.run,
  }));

  const { run, send } = useMissingRun(kind, coveId, presses.run, dispatch);
  const running = runningOf(presses.run, run);
  const held = running !== null || startedNothing(presses.run);
  const list = useMissingPage(kind, coveId, view, presses.arrival, held, dispatch);
  const pressCard = useCardPresses(kind, coveId, dispatch);
  const entryAdd = useEntryAdd(kind, coveId, dispatch);
  // Where the add control that opened the panel sits, or null while the panel is closed.
  const [choosingAt, setChoosingAt] = useState<HTMLElement | null>(null);

  const setup = useSetup().state;
  const { canChange, canOpenSettings } = useAccess();
  // No setup change lifts a missing permission, so it is stated first.
  const setupReason = canChange ? setup.sentence : CHANGE_NEEDS_CONFIGURE_PERMISSION;

  const { page } = list;
  const names = {
    provider: page?.providerName ?? THE_METADATA_SOURCE,
    kind,
    entity: `this ${kind}`,
  };
  const outcome = runOutcome(presses.run, run);
  const ticks = useTicks(page, running === null && outcome === null);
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
      onMarkAll={(verb) => {
        send({ kind: "everything", verb, narrowing: { q: view.q, filters: view.filters } });
      }}
      list={list}
      provider={names.provider}
      setupReason={setupReason}
      running={running}
    />
  );

  const stated =
    answer === null || answer.kind === "statedByTheNotice" ? null : (
      <StatedReason
        kind={answer.kind}
        sentence={reasonSentence(answer, names)}
        onClearFilters={
          filtersActive
            ? () => {
                changeView({ filters: {} });
              }
            : null
        }
        onClearSearch={
          searchActive
            ? () => {
                changeView({ q: "" });
              }
            : null
        }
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

  const standsAlone =
    answer !== null && (answer.kind === "statedByTheNotice" || lookOf(answer.kind).replacesTheGrid);

  const content = (
    <>
      {page?.unmatchedVideos != null && layout !== "reasonAlone" && (
        <UnmatchedVideosLine videos={page.unmatchedVideos} provider={names.provider} />
      )}
      {stated}
      {!standsAlone && (
        <MissingGrid
          cards={page?.cards ?? []}
          provider={names.provider}
          ticks={ticks}
          presses={presses.cards}
          running={running}
          narrowing={view}
          onPress={pressCard}
          setupReason={setupReason}
        />
      )}
    </>
  );

  return (
    <CoveLinksContext value={canOpenSettings}>
      <div>
        {layout !== "reasonAlone" && (
          <>
            {(gap?.cause === "notAsked" || gap?.cause === "adding") && (
              <CatalogueNotice
                gap={gap}
                entityName={names.entity}
                canChange={canChange}
                setupReason={setupReason}
                inFlight={adding}
                failure={addFailed}
                onAdd={() => {
                  entryAdd.add("trackOnly");
                }}
              />
            )}
            {/* Stated once for the tab. Each control it disables carries it too, off screen. */}
            {setupReason !== null && (
              <div className="mb-3">
                <RefusalNotice reason={setupReason} />
              </div>
            )}
            {/* Cove's own panel for a failed list takes no sentence of ours, so the cause is here. */}
            {listNotRead !== null && (
              <p role="alert" className="mb-3 text-sm text-secondary">
                {listNotRead}
              </p>
            )}
          </>
        )}
        {layout === "list" ? (
          <MissingList
            list={list}
            entityName={names.entity}
            gap={gap}
            notRead={listNotRead}
            view={view}
            onChangeView={changeView}
            ticks={ticks}
            running={running}
            outcome={outcome}
            onSend={send}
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
            anchor={choosingAt}
            onChoose={(mode) => {
              setChoosingAt(null);
              if (mode !== null) entryAdd.add(mode);
            }}
          />
        )}
      </div>
    </CoveLinksContext>
  );
}

function UnmatchedVideosLine({
  videos,
  provider,
}: Readonly<{ videos: MissingUnmatchedVideos; provider: string }>) {
  return (
    <p className="mb-3 text-sm text-secondary">
      {unmatchedVideosLine(videos, provider)}{" "}
      <InAppLink href={unmatchedVideosAddress(videos)}>
        {showUnmatchedVideos(videos.count)}
      </InAppLink>
    </p>
  );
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
