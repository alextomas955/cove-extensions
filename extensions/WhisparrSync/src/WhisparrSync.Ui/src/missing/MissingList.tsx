import { useEffect, useMemo, useRef, useState, type ReactNode } from "react";
import { createPortal } from "react-dom";
import { ExternalLink } from "lucide-react";
import { ListPage } from "@cove/runtime/components";

import { OutcomeLine, type Outcome } from "../common/ui/OutcomeLine";
import { FOCUS_RING } from "../common/ui/PlaceSentence";
import { AtTheSource } from "../common/ui/SceneAtSource";
import type { CatalogueGap } from "./catalogueGap";
import {
  catalogueCanStillGrow,
  catalogueStoppedShort,
  exclusionWasRemoved,
  MISSING_SEARCH,
  MISSING_TITLE,
  sceneWasExcluded,
  SELECT_SHOWN,
} from "./missingCopy";
import {
  criteriaFor,
  filtersOf,
  findFilterOf,
  MENUS_WITHOUT_SCENES,
  objectFilterOf,
  showsExcludedScenes,
  SORT_OPTIONS,
  viewChangeOf,
} from "./missingFindFilter";
import { MissingSelectionActions } from "./MissingSelectionActions";
import type { SceneThatLeft } from "./missingPresses";
import type { MissingRun } from "./missingRun";
import { MAX_PER_PAGE, type MissingView } from "./missingView";
import { studioSections } from "./StudioFilter";
import type { PageRead } from "./useMissingPage";
import type { Ticks } from "./useTicks";

// Cove keeps one card size for its whole library, under the name its Videos tab reads it by.
const CARD_SIZE_ENTITY = "videos";

export function MissingList({
  list,
  provider,
  entityName,
  gap,
  notRead,
  view,
  onChangeView,
  ticks,
  running,
  outcome,
  left,
  onSend,
  downloadsPaused,
  onSearchPressed,
  toolbar,
  setupReason,
  children,
}: Readonly<{
  list: PageRead;
  provider: string;
  entityName: string;
  gap: CatalogueGap | null;
  notRead: string | null;
  view: MissingView;
  onChangeView: (change: Partial<MissingView>) => void;
  ticks: Ticks;
  running: MissingRun | null;
  outcome: Outcome | null;
  left: SceneThatLeft | null;
  onSend: (run: MissingRun) => void;
  downloadsPaused: boolean;
  onSearchPressed: () => void;
  toolbar: ReactNode;
  setupReason: string | null;
  children: ReactNode;
}>) {
  const { page, pageIsOutgoing } = list;
  const isLoading = page === null && notRead === null;
  const hasMenus = page !== null && page.facets.length > 0;
  const facets = hasMenus || notRead !== null ? page?.facets : MENUS_WITHOUT_SCENES;
  const criteria = useMemo(() => criteriaFor(facets ?? [], view.filters), [facets, view.filters]);
  const customSections = useMemo(
    () => studioSections(facets ?? [], view.filters),
    [facets, view.filters],
  );
  const objectFilter = useMemo(() => objectFilterOf(view.filters), [view.filters]);
  const countNotRead = useCountNotRead(view, page !== null, pageIsOutgoing);

  const { selectedIds } = ticks;
  const aboveTheCards = lineAboveCards(list, entityName, gap);
  // Cove keeps the selection bar in view, so the answer to its buttons stands in it. With nothing
  // selected there is no bar, and the answer stands above the cards.
  const outcomeAbove = selectedIds.size === 0 ? outcome : null;

  return (
    <ListPage
      title={MISSING_TITLE}
      manageDocumentTitle={false}
      searchPlaceholder={MISSING_SEARCH}
      filter={findFilterOf(view)}
      onFilterChange={(next) => onChangeView(viewChangeOf(next))}
      totalCount={page?.catalogueSize ?? 0}
      isLoading={isLoading}
      // The first hides the count. The second holds the page numbers, which are worked out from it.
      summaryLoading={countNotRead}
      totalCountPending={countNotRead}
      error={notRead === null ? null : new Error(notRead)}
      onRetry={list.refresh}
      sortOptions={SORT_OPTIONS}
      criteriaDefinitions={criteria}
      customFilterSections={customSections}
      objectFilter={objectFilter}
      onObjectFilterChange={(next) => onChangeView({ filters: filtersOf(next), page: 1 })}
      maxPageSize={MAX_PER_PAGE}
      cardSizeEntityType={CARD_SIZE_ENTITY}
      displayMode="grid"
      selectedIds={selectedIds}
      selectAllLabel={SELECT_SHOWN}
      onSelectAll={ticks.selectShown}
      onInvertSelection={ticks.invert}
      onSelectNone={ticks.selectNone}
      selectionMetadata={<SelectionOutcome outcome={outcome} />}
      selectionActions={
        <MissingSelectionActions
          selectedCount={selectedIds.size}
          running={running}
          onSend={(verb) => onSend({ kind: "scenes", verb, providerSceneIds: [...selectedIds] })}
          downloadsPaused={downloadsPaused}
          onSearchPressed={onSearchPressed}
          showsExcluded={showsExcludedScenes(view.filters)}
          setupReason={setupReason}
        />
      }
      renderOperations={() => toolbar}
    >
      <OutcomeLine outcome={outcomeAbove} className={outcomeAbove === null ? undefined : "mb-2"} />
      <SceneLeftLine left={left} provider={provider} />
      {aboveTheCards !== null && (
        <p role="status" aria-live="polite" className="mb-3 text-sm text-secondary">
          {aboveTheCards}
        </p>
      )}
      {children}
    </ListPage>
  );
}

/**
 * A line of its own at the foot of Cove's selection bar. Cove draws the metadata of a selection in
 * the narrow column beside the count.
 */
function SelectionOutcome({ outcome }: Readonly<{ outcome: Outcome | null }>) {
  const [place, setPlace] = useState<HTMLSpanElement | null>(null);
  const bar = place?.closest('[role="group"]') ?? null;
  const line = (
    // Out of the flow while it is empty, or the bar keeps a gap for it. Ordered last, because Cove can
    // add a part of the bar behind it.
    <div className={outcome === null ? "sr-only" : "order-1 col-span-full"}>
      <OutcomeLine outcome={outcome} />
    </div>
  );

  return (
    <>
      <span ref={setPlace} hidden />
      {bar === null ? line : createPortal(line, bar)}
    </>
  );
}

/** The pressed button went with its card, so the line takes the focus that went with them. */
function SceneLeftLine({
  left,
  provider,
}: Readonly<{ left: SceneThatLeft | null; provider: string }>) {
  const line = useRef<HTMLDivElement>(null);
  const sceneId = left?.providerSceneId;
  useEffect(() => {
    if (sceneId !== undefined && document.activeElement === document.body) {
      line.current?.focus({ preventScroll: true });
    }
  }, [sceneId]);

  return (
    <div ref={line} tabIndex={-1} className={`focus:outline-none ${left === null ? "" : "mb-2"}`}>
      <OutcomeLine
        outcome={left && { mark: "done", sentence: leftSentence(left), name: left.title }}
        nameLink={
          left === null || left.sceneUrl === null ? undefined : (
            <AtTheSource
              url={left.sceneUrl}
              title={left.title}
              provider={provider}
              inSentence
              className={`font-medium text-foreground hover:text-accent ${FOCUS_RING}`}
              mark={<ExternalLink className="ml-1 inline h-3 w-3 text-muted" aria-hidden="true" />}
            >
              {left.title}
            </AtTheSource>
          )
        }
      />
    </div>
  );
}

function leftSentence({ title, by, state }: SceneThatLeft): string {
  return by === "exclude"
    ? sceneWasExcluded(title)
    : exclusionWasRemoved(title, state === "monitored");
}

/** Null for a grid with no cards, which states its own reason. */
function lineAboveCards(
  { page }: PageRead,
  entityName: string,
  gap: CatalogueGap | null,
): string | null {
  if (page === null || page.cards.length === 0) return null;
  switch (gap?.cause) {
    case "canStillGrow":
      return catalogueCanStillGrow(gap, entityName);
    case "stopped":
      return catalogueStoppedShort(gap, entityName);
    default:
      return null;
  }
}

/**
 * A page turn, a sort and a page size keep the list, so the count of the page on screen still
 * holds. Another search or filter is another list.
 */
function useCountNotRead(view: MissingView, pageLanded: boolean, pageIsOutgoing: boolean): boolean {
  const narrowing = JSON.stringify([view.q, view.filters]);
  const [counted, setCounted] = useState(narrowing);
  const another = counted !== narrowing;
  if (pageLanded && !pageIsOutgoing && another) setCounted(narrowing);
  return pageIsOutgoing && another;
}
