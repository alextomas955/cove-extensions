import type { AsyncRead } from "../common/ui/asyncRegionLogic";
import type { MissingPageView } from "../wire";
import {
  catalogueGap,
  excludesOlderScenes,
  type ArrivalWatch,
  type EntityCatalogueReading,
} from "./catalogueGapLogic";
import {
  catalogueCanStillGrow,
  GRID_SENTENCE,
  type ListNames,
  type ShortList,
} from "./missingCopy";

type StatedKind = keyof typeof GRID_SENTENCE;

export type GridReason =
  | { readonly kind: StatedKind }
  /** An empty list that Whisparr can still be adding to. */
  | ({ readonly kind: "scenesCanStillArrive" } & ShortList);

/**
 * `statedByTheNotice` is an empty list whose reason is the notice above the grid. Null is a list
 * whose cards are the answer.
 */
export type GridAnswer = GridReason | { readonly kind: "statedByTheNotice" } | null;

export interface GridReasonLook {
  /** The sentence is then an alert. */
  readonly failed: boolean;
  /** Otherwise the sentence stands above a page of cards. */
  readonly replacesTheGrid: boolean;
  /** What the user can drop to clear the reason. */
  readonly clears: "nothing" | "filters" | "filtersAndSearch";
  /** Adding the entity to Whisparr clears the reason. */
  readonly addIsOffered: boolean;
  /** The list is omitted, because an empty one would read as a factual zero. */
  readonly noAnswerIsPossible: boolean;
}

const USUAL: GridReasonLook = {
  failed: false,
  replacesTheGrid: true,
  clears: "nothing",
  addIsOffered: false,
  noAnswerIsPossible: false,
};

const UNUSUAL: Partial<Record<GridReason["kind"], Partial<GridReasonLook>>> = {
  noScenesMatchTheseFilters: { clears: "filtersAndSearch" },
  noTitlesMatch: { clears: "filtersAndSearch" },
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
  whisparrNotReached: { failed: true, noAnswerIsPossible: true },
  whisparrCatalogueNotRead: { failed: true, noAnswerIsPossible: true },
  // Whisparr answers the same list again, so reading again cannot clear it.
  whisparrCatalogueTooLarge: { failed: true, noAnswerIsPossible: true },
  // The catalogue was read and only the exclusions were not, so the cards are still worth showing.
  whisparrExclusionsNotRead: { replacesTheGrid: false },
  // Every other list can still be read.
  whisparrExcludedScenesNotRead: { failed: true, noAnswerIsPossible: true, clears: "filters" },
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
  readonly readRefused: boolean;
  /** The setup check could not reach Whisparr, which then explains each failed read. */
  readonly whisparrIsDown: boolean;
  /** Null before a page answered. */
  readonly view: MissingPageView | null;
  readonly filtersActive: boolean;
  readonly searchActive: boolean;
  /** Undefined before the monitoring read answered. */
  readonly entity: EntityCatalogueReading | undefined;
  /** Null before a read landed. */
  readonly arrival: ArrivalWatch | null;
}

/** Null also while the first read is in flight. */
export function gridAnswer(situation: GridSituation): GridAnswer {
  const { view, whisparrIsDown } = situation;

  const failed = failedRead(situation);
  if (failed !== null) return failed;
  if (view === null) return null;

  const refused = refusedRead(view);
  if (whisparrIsDown && saysWhisparrDidNotAnswer(view)) {
    // With cards on screen, the notice above the list says it.
    if (view.cards.length > 0) return null;
    if (refused !== null) return { kind: "whisparrNotReached" };
  }
  if (refused !== null) return refused;

  // Owned and excluded scenes are subtracted before paging, so an empty page in a list that still
  // holds scenes is a page past the end, and the tab moves to the last page.
  if (view.cards.length > 0 || view.catalogueSize > 0) return null;
  return emptyListReason(view, situation);
}

function failedRead({ read, readRefused, whisparrIsDown }: GridSituation): GridReason | null {
  if (!read.failed) return null;
  if (readRefused) return { kind: "listNotPermitted" };
  if (!read.hasContent) return { kind: whisparrIsDown ? "whisparrNotReached" : "listNotLoaded" };
  // The notice above the list says that Whisparr is down.
  return whisparrIsDown ? null : { kind: "readIsStale" };
}

function refusedRead({ refusal, cards }: MissingPageView): GridReason | null {
  switch (refusal) {
    case "none":
      return null;
    case "whisparrExclusionsNotRead":
      return cards.length > 0 ? { kind: refusal } : null;
    default:
      return { kind: refusal };
  }
}

function saysWhisparrDidNotAnswer({ refusal }: MissingPageView): boolean {
  return (
    refusal === "whisparrCatalogueNotRead" ||
    refusal === "whisparrExclusionsNotRead" ||
    refusal === "whisparrExcludedScenesNotRead"
  );
}

function emptyListReason(view: MissingPageView, situation: GridSituation): GridAnswer {
  if (situation.filtersActive) return { kind: "noScenesMatchTheseFilters" };
  if (situation.searchActive) return { kind: "noTitlesMatch" };
  // A source that counts nothing for an entity it has an id for most often means a wrong id, and
  // saying that the user owns everything would hide that.
  if (view.providerCatalogueCount === 0) return { kind: "sourceListsNoScenes" };
  if (excludesOlderScenes(situation.entity)) return { kind: "onlyNewReleasesFollowed" };

  // Whisparr adds a newly monitored entity's scenes over the following minutes, so an empty list
  // before then says nothing about ownership.
  const gap = catalogueGap(view, situation.entity, situation.arrival);
  switch (gap?.cause) {
    case "notAsked":
    case "adding":
      // Without a list there is no filter, and the filter is the way back to an excluded scene.
      if (view.excludedCount > 0) break;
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
  // Nothing here says that the user owns every scene the source has.
  return {
    kind:
      view.providerCatalogueCount !== null &&
      view.instanceCatalogueCount >= view.providerCatalogueCount
        ? "nothingMissing"
        : "nothingWhisparrListsIsMissing",
  };
}

/**
 * `reasonAlone`: there is no list to search, refresh or mark. A refused read after a page landed
 * still holds that page, so the page itself does not show this. `noListYet`: Whisparr does not have
 * the entity, or is still to add its first scenes. `refreshOnly`: any other reason that there is no
 * list. Cove's list page states a count, and there is none.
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

/** Null where the list was read, or where a new read could not answer. */
export function listNotReadSentence(answer: GridAnswer, names: ListNames): string | null {
  if (answer === null || answer.kind === "statedByTheNotice") return null;
  return layoutFor(answer) === "list" && lookOf(answer.kind).failed
    ? reasonSentence(answer, names)
    : null;
}
