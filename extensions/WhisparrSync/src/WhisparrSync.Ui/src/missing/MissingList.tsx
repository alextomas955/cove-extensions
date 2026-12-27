/** Cove's list page around the cards: its toolbar, its selection bar and the lines above the cards. */
import { useMemo, useState, type ReactNode } from "react";
import { ListPage } from "@cove/runtime/components";

import { OutcomeLine, type StatusOutcome } from "../common/ui/OutcomeLine";
import type { CatalogueGap } from "./catalogueGapLogic";
import {
  catalogueCanStillGrow,
  catalogueStoppedShort,
  MISSING_SEARCH,
  MISSING_TITLE,
  onlyNewReleasesListed,
  SELECT_SHOWN,
} from "./missingCopy";
import {
  criteriaFor,
  filtersOf,
  findFilterOf,
  objectFilterOf,
  SORT_OPTIONS,
  viewChangeOf,
} from "./missingFindFilter";
import { MissingSelectionActions } from "./MissingSelectionActions";
import type { MissingRun } from "./missingRunLogic";
import { MAX_PER_PAGE, type MissingView } from "./missingUrlLogic";
import type { PageRead } from "./useMissingPage";
import type { Ticks } from "./useTicks";

// Cove keeps one card size for its whole library, and this is the name its Videos tab reads it by.
const CARD_SIZE_ENTITY = "videos";

export function MissingList({
  list,
  entityName,
  gap,
  notRead,
  view,
  onChangeView,
  ticks,
  running,
  outcome,
  onSend,
  toolbar,
  setupReason,
  coveLinks,
  children,
}: Readonly<{
  list: PageRead;
  entityName: string;
  gap: CatalogueGap | null;
  /** Why the list was not read, or null where it was or is being read. */
  notRead: string | null;
  view: MissingView;
  onChangeView: (change: Partial<MissingView>) => void;
  ticks: Ticks;
  /** The run this browser started and is still waiting on, or null where none is. */
  running: MissingRun | null;
  /** What the last run or the press that asked for it has to say, or null. */
  outcome: StatusOutcome | null;
  onSend: (run: MissingRun) => void;
  toolbar: ReactNode;
  /** Why no verb can be sent while a setup check fails, or null once every check passed. */
  setupReason: string | null;
  /** False for an account Cove shows no settings page to. */
  coveLinks: boolean;
  children: ReactNode;
}>) {
  const { page, pageIsOutgoing } = list;
  const facets = page?.facets;
  const criteria = useMemo(() => criteriaFor(facets ?? [], view.filters), [facets, view.filters]);
  const objectFilter = useMemo(() => objectFilterOf(view.filters), [view.filters]);
  const countNotRead = useCountNotRead(view, page !== null, pageIsOutgoing);

  const { selectedIds } = ticks;
  const aboveTheCards = lineAboveCards(list, entityName, gap);
  // Cove keeps the selection bar in view wherever the page is scrolled, so the answer to its buttons
  // stands in it. With nothing selected there is no bar, and the answer stands above the cards.
  const outcomeAbove = selectedIds.size === 0 ? outcome : null;

  return (
    <ListPage
      title={MISSING_TITLE}
      manageDocumentTitle={false}
      searchPlaceholder={MISSING_SEARCH}
      filter={findFilterOf(view)}
      onFilterChange={(next) => {
        onChangeView(viewChangeOf(next));
      }}
      totalCount={page?.catalogueSize ?? 0}
      isLoading={page === null && notRead === null}
      // The first hides the count. The second holds the page numbers, which are worked out from it.
      summaryLoading={countNotRead}
      totalCountPending={countNotRead}
      error={notRead === null ? null : new Error(notRead)}
      onRetry={list.refresh}
      sortOptions={SORT_OPTIONS}
      criteriaDefinitions={criteria}
      objectFilter={objectFilter}
      onObjectFilterChange={(next) => {
        onChangeView({ filters: filtersOf(next), page: 1 });
      }}
      maxPageSize={MAX_PER_PAGE}
      cardSizeEntityType={CARD_SIZE_ENTITY}
      displayMode="grid"
      selectedIds={selectedIds}
      selectAllLabel={SELECT_SHOWN}
      onSelectAll={ticks.selectShown}
      onInvertSelection={ticks.invert}
      onSelectNone={ticks.selectNone}
      selectionMetadata={
        <OutcomeLine
          kind={outcome?.kind ?? "muted"}
          sentence={outcome?.sentence ?? null}
          coveLinks={coveLinks}
        />
      }
      selectionActions={
        <MissingSelectionActions
          selectedCount={selectedIds.size}
          running={running}
          onSend={(verb) => {
            onSend({ kind: "scenes", verb, providerSceneIds: [...selectedIds] });
          }}
          setupReason={setupReason}
        />
      }
      renderOperations={() => toolbar}
    >
      <OutcomeLine
        kind={outcomeAbove?.kind ?? "muted"}
        sentence={outcomeAbove?.sentence ?? null}
        coveLinks={coveLinks}
        className={outcomeAbove === null ? undefined : "mb-2"}
      />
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
 * The sentence above the cards of a list that does not cover every scene, or null. A grid with no
 * cards states its own reason, and the notice above the list states the two other gaps.
 */
function lineAboveCards(
  { page, entity }: PageRead,
  entityName: string,
  gap: CatalogueGap | null,
): string | null {
  if (page === null || page.cards.length === 0) return null;
  if (entity?.scope === "futureScenes") return onlyNewReleasesListed(entityName);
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
