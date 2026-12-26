/**
 * Which reason the grid states, and what each one offers.
 *
 * A grid with no cards always names a cause.
 */
import type { AsyncRead } from "../common/ui/asyncRegionLogic";
import type { MissingPageView } from "../wire";
import { catalogueGap, type ArrivalWatch, type EntityCatalogueReading } from "./catalogueGapLogic";
import {
  catalogueCanStillGrow,
  GRID_SENTENCE,
  type ListNames,
  type ShortList,
} from "./missingCopy";

/** A reason with a sentence that needs no figures. */
type StatedKind = keyof typeof GRID_SENTENCE;

export type GridReason =
  | { readonly kind: StatedKind }
  /** An empty list that Whisparr can still be adding to. */
  | ({ readonly kind: "scenesCanStillArrive" } & ShortList);

/**
 * What a list shows besides its cards: a reason of its own, or nothing at all, because the notice
 * above the grid is the reason the list is empty. Null is a list whose cards are the answer.
 */
export type GridAnswer = GridReason | { readonly kind: "statedByTheNotice" } | null;

export interface GridReasonLook {
  /** A read failed, so the sentence is announced as an alert. */
  readonly failed: boolean;
  /** The sentence stands in the grid's place rather than above a page of cards. */
  readonly replacesTheGrid: boolean;
  /** Dropping the search and the filters in force clears the reason. */
  readonly clearingIsOffered: boolean;
  /** Adding the entity to Whisparr clears the reason. */
  readonly addIsOffered: boolean;
  /**
   * No retry and no change of view could answer, so the list is omitted rather than given an empty
   * state that would read as a factual zero.
   */
  readonly noAnswerIsPossible: boolean;
}

const USUAL: GridReasonLook = {
  failed: false,
  replacesTheGrid: true,
  clearingIsOffered: false,
  addIsOffered: false,
  noAnswerIsPossible: false,
};

// Each reason that differs from the usual one, and in what.
const UNUSUAL: Partial<Record<GridReason["kind"], Partial<GridReasonLook>>> = {
  noScenesMatchTheseFilters: { clearingIsOffered: true },
  noTitlesMatch: { clearingIsOffered: true },
  listNotLoaded: { failed: true },
  // Reading again needs the same permission, so nothing on the tab can answer.
  listNotPermitted: { failed: true, noAnswerIsPossible: true },
  providerUnreachable: { failed: true },
  providerRefusedKey: { noAnswerIsPossible: true },
  noMetadataProviderConfigured: { noAnswerIsPossible: true },
  noProviderIdForEntity: { noAnswerIsPossible: true },
  severalProviderIdsForEntity: { noAnswerIsPossible: true },
  noInstanceConnected: { noAnswerIsPossible: true },
  // Whisparr lists scenes only for an entity it holds, so nothing else here can produce a list.
  entityNotInWhisparr: { addIsOffered: true },
  whisparrCatalogueNotRead: { failed: true },
  // Whisparr answers the same list again, so reading again cannot clear it.
  whisparrCatalogueTooLarge: { failed: true, noAnswerIsPossible: true },
  // The catalogue was read and only the exclusions were not, so the cards are still worth showing.
  whisparrExclusionsNotRead: { replacesTheGrid: false },
  readIsStale: { replacesTheGrid: false },
};

export function lookOf(kind: GridReason["kind"]): GridReasonLook {
  return { ...USUAL, ...UNUSUAL[kind] };
}

export function reasonSentence(reason: GridReason, names: ListNames): string {
  return reason.kind === "scenesCanStillArrive"
    ? catalogueCanStillGrow(reason, names.entity)
    : GRID_SENTENCE[reason.kind](names);
}

export interface GridSituation {
  readonly read: AsyncRead;
  /** The last read failed because Cove refused the caller for want of a permission. */
  readonly readRefused: boolean;
  /** The last page that answered, or null before one has. */
  readonly view: MissingPageView | null;
  readonly filtersActive: boolean;
  readonly searchActive: boolean;
  /** What the entity's monitoring read answered, or undefined before it has. */
  readonly entity: EntityCatalogueReading | undefined;
  /** How Whisparr's count moved over the reads so far, or null before one landed. */
  readonly arrival: ArrivalWatch | null;
}

/** Null covers a first read still in flight too. */
export function gridAnswer(situation: GridSituation): GridAnswer {
  const { read, view } = situation;

  if (read.failed) {
    if (situation.readRefused) return { kind: "listNotPermitted" };
    return { kind: read.hasContent ? "readIsStale" : "listNotLoaded" };
  }
  if (view === null) return null;

  const refused = refusedRead(view);
  if (refused !== null) return refused;

  // Owned and excluded scenes are subtracted before paging, so an empty page in a list that still
  // holds scenes is a page past the end, and the tab moves to the last page. Every empty-list
  // reason would contradict the stated size.
  if (view.cards.length > 0 || view.catalogueSize > 0) return null;
  return emptyListReason(view, situation);
}

function refusedRead({ refusal, cards }: MissingPageView): GridReason | null {
  switch (refusal) {
    case "none":
      return null;
    // Stated above the cards, so it is only the answer while there are cards.
    case "whisparrExclusionsNotRead":
      return cards.length > 0 ? { kind: refusal } : null;
    default:
      return { kind: refusal };
  }
}

function emptyListReason(view: MissingPageView, situation: GridSituation): GridAnswer {
  if (situation.filtersActive) return { kind: "noScenesMatchTheseFilters" };
  if (situation.searchActive) return { kind: "noTitlesMatch" };
  // A source counting nothing for an entity it has an id for most often means the id names the
  // wrong entity, and claiming the reader owns everything would hide that.
  if (view.providerCatalogueCount === 0) return { kind: "sourceListsNoScenes" };
  // Whisparr excludes every scene a new-releases-only entity released before its date, so the list
  // holds only what came out since.
  if (situation.entity?.scope === "futureScenes") return { kind: "onlyNewReleasesFollowed" };

  // Whisparr adds a newly monitored entity's scenes over the following minutes, so an empty list
  // before it catches up says nothing about ownership.
  const gap = catalogueGap(view, situation.entity, situation.arrival);
  switch (gap?.cause) {
    case "notAsked":
    case "adding":
      return { kind: "statedByTheNotice" };
    case "canStillGrow":
      // Once the count stopped at zero, the list is no longer read again on its own.
      return situation.arrival?.settled === true
        ? { kind: "scenesNotAddedYet" }
        : { kind: "scenesCanStillArrive", listed: gap.listed, counted: gap.counted };
    case "stopped":
    case undefined:
      break;
  }
  if (view.excludedCount > 0) return { kind: "nothingMissingButExcluded" };
  // Where Whisparr stopped short of the source's count, or the source gave none, nothing says that
  // the reader owns every scene the source has.
  return {
    kind:
      view.providerCatalogueCount !== null &&
      view.instanceCatalogueCount >= view.providerCatalogueCount
        ? "nothingMissing"
        : "nothingWhisparrListsIsMissing",
  };
}

/**
 * What the tab draws around the grid.
 *
 * `reasonAlone` is the reason with nothing around it. With nothing connected, or a caller Cove
 * refuses the list, there is no list to search, refresh, mark or page through. A refused read after
 * a page landed still holds that page, so the page itself is no guide.
 * `noListYet` is an entity Whisparr does not have, or one whose first scenes are still to be added.
 * Each says so with the control that adds them, and there is nothing to search or mark.
 * `refreshOnly` is any other reason no read of the list can clear. Cove's list page states a count,
 * and with no list there is none to state.
 */
export type MissingLayout = "reasonAlone" | "noListYet" | "refreshOnly" | "list";

export function layoutFor(answer: GridAnswer): MissingLayout {
  if (answer === null) return "list";
  switch (answer.kind) {
    case "noInstanceConnected":
    case "listNotPermitted":
      return "reasonAlone";
    case "entityNotInWhisparr":
    case "statedByTheNotice":
      return "noListYet";
    default:
      return lookOf(answer.kind).noAnswerIsPossible ? "refreshOnly" : "list";
  }
}

/**
 * Why the list was not read, where a new read can answer and the search and the filters stay, or
 * null.
 */
export function listNotReadSentence(answer: GridAnswer, names: ListNames): string | null {
  if (answer === null || answer.kind === "statedByTheNotice") return null;
  return layoutFor(answer) === "list" && lookOf(answer.kind).failed
    ? reasonSentence(answer, names)
    : null;
}
