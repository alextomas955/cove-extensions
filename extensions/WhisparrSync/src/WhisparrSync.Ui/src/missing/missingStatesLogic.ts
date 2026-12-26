/**
 * Which of the grid's stated reasons is in force, and what each one offers.
 *
 * A grid with no cards always names a cause.
 */
import {
  catalogueCanStillGrow,
  ENTITY_NOT_IN_WHISPARR,
  MISSING_LIST_NEEDS_VIDEOS_VIEW,
  MISSING_LIST_NOT_LOADED,
  NOTHING_MISSING,
  NOTHING_MISSING_BUT_EXCLUDED,
  NOTHING_WHISPARR_LISTS_IS_MISSING,
  NO_INSTANCE_CONNECTED,
  NO_METADATA_PROVIDER_CONFIGURED,
  NO_PROVIDER_ID_FOR_ENTITY,
  NO_SCENES_MATCH_THESE_FILTERS,
  NO_TITLES_MATCH,
  ONLY_NEW_RELEASES_FOLLOWED,
  PROVIDER_UNREACHABLE,
  READ_IS_STALE,
  SELECT_REFRESH_TO_TRY_AGAIN,
  SCENES_NOT_ADDED_YET,
  SOURCE_LISTS_NO_SCENES,
  WHISPARR_CATALOGUE_NOT_READ,
  WHISPARR_CATALOGUE_TOO_LARGE,
  WHISPARR_EXCLUSIONS_NOT_READ,
} from "../common/ui/copy";
import type { AsyncRead } from "../common/ui/asyncRegionLogic";
import type { MissingPageView } from "../wire";
import {
  catalogueGap,
  type ArrivalWatch,
  type CatalogueGap,
  type EntityCatalogueReading,
} from "./missingIngestLogic";

export type MissingGridStateKind =
  | "nothingMissing"
  | "nothingWhisparrListsIsMissing"
  | "nothingMissingButExcluded"
  | "sourceListsNoScenes"
  | "scenesCanStillArrive"
  | "scenesNotAddedYet"
  | "onlyNewReleasesFollowed"
  | "noScenesMatchTheseFilters"
  | "noTitlesMatch"
  | "listNotLoaded"
  | "listNotPermitted"
  | "providerUnreachable"
  | "noMetadataProviderConfigured"
  | "noProviderIdForEntity"
  | "noInstanceConnected"
  | "entityNotInWhisparr"
  | "whisparrCatalogueNotRead"
  | "whisparrCatalogueTooLarge"
  | "whisparrExclusionsNotRead"
  | "readIsStale";

/** What a list with no cards shows: a state of its own, or the notice above the grid. */
type MissingGridAnswer = MissingGridStateKind | "statedByTheNotice";

export interface MissingGridState {
  readonly sentence: string;
  /** A read failed, so the sentence is announced as an alert. */
  readonly failed: boolean;
  /** The sentence stands in the grid's place rather than above a page of cards. */
  readonly replacesTheGrid: boolean;
  /** The reason is cleared by dropping the facet selections. */
  readonly clearFiltersIsOffered: boolean;
  /** The reason is cleared by dropping the title search. */
  readonly clearSearchIsOffered: boolean;
  /** The reason is cleared by adding the entity to Whisparr, which the surface offers. */
  readonly addIsOffered: boolean;
  /**
   * No retry and no change of view could answer, so the grid is omitted rather than given an empty
   * state that would read as a factual zero.
   */
  readonly noAnswerIsPossible: boolean;
}

const NEITHER_ESCAPE = {
  clearFiltersIsOffered: false,
  clearSearchIsOffered: false,
  addIsOffered: false,
} as const;

// Total by type, so a kind added to the union fails this build.
const STATES: Record<MissingGridStateKind, MissingGridState> = {
  nothingMissing: {
    sentence: NOTHING_MISSING,
    failed: false,
    replacesTheGrid: true,
    noAnswerIsPossible: false,
    ...NEITHER_ESCAPE,
  },
  // Whisparr stopped short of the source's count, or the source gave none, so nothing says the
  // reader owns every scene the source has.
  nothingWhisparrListsIsMissing: {
    sentence: NOTHING_WHISPARR_LISTS_IS_MISSING,
    failed: false,
    replacesTheGrid: true,
    noAnswerIsPossible: false,
    ...NEITHER_ESCAPE,
  },
  nothingMissingButExcluded: {
    sentence: NOTHING_MISSING_BUT_EXCLUDED,
    failed: false,
    replacesTheGrid: true,
    noAnswerIsPossible: false,
    ...NEITHER_ESCAPE,
  },
  sourceListsNoScenes: {
    sentence: SOURCE_LISTS_NO_SCENES,
    failed: false,
    replacesTheGrid: true,
    noAnswerIsPossible: false,
    ...NEITHER_ESCAPE,
  },
  // Stated with the gap's counts, which `describeGridState` fills in.
  scenesCanStillArrive: {
    sentence: "",
    failed: false,
    replacesTheGrid: true,
    noAnswerIsPossible: false,
    ...NEITHER_ESCAPE,
  },
  // The count stopped at zero, so the list is no longer read again on its own.
  scenesNotAddedYet: {
    sentence: SCENES_NOT_ADDED_YET,
    failed: false,
    replacesTheGrid: true,
    noAnswerIsPossible: false,
    ...NEITHER_ESCAPE,
  },
  // The way out the sentence names starts with a change of scope, which takes the tab out of this
  // state. Until then a read answers the same.
  onlyNewReleasesFollowed: {
    sentence: ONLY_NEW_RELEASES_FOLLOWED,
    failed: false,
    replacesTheGrid: true,
    noAnswerIsPossible: false,
    ...NEITHER_ESCAPE,
  },
  noScenesMatchTheseFilters: {
    sentence: NO_SCENES_MATCH_THESE_FILTERS,
    failed: false,
    replacesTheGrid: true,
    noAnswerIsPossible: false,
    clearFiltersIsOffered: true,
    // Drawn only while a search narrows the list as well.
    clearSearchIsOffered: true,
    addIsOffered: false,
  },
  noTitlesMatch: {
    sentence: NO_TITLES_MATCH,
    failed: false,
    replacesTheGrid: true,
    noAnswerIsPossible: false,
    clearFiltersIsOffered: false,
    clearSearchIsOffered: true,
    addIsOffered: false,
  },
  // Cove's own route did not answer, so the metadata source was never asked.
  listNotLoaded: {
    sentence: MISSING_LIST_NOT_LOADED,
    failed: true,
    replacesTheGrid: true,
    noAnswerIsPossible: false,
    ...NEITHER_ESCAPE,
  },
  // Reading again needs the same permission, so nothing on the tab can answer.
  listNotPermitted: {
    sentence: MISSING_LIST_NEEDS_VIDEOS_VIEW,
    failed: true,
    replacesTheGrid: true,
    noAnswerIsPossible: true,
    ...NEITHER_ESCAPE,
  },
  providerUnreachable: {
    sentence: PROVIDER_UNREACHABLE,
    failed: true,
    replacesTheGrid: true,
    noAnswerIsPossible: false,
    ...NEITHER_ESCAPE,
  },
  noMetadataProviderConfigured: {
    sentence: NO_METADATA_PROVIDER_CONFIGURED,
    failed: false,
    replacesTheGrid: true,
    noAnswerIsPossible: true,
    ...NEITHER_ESCAPE,
  },
  noProviderIdForEntity: {
    sentence: NO_PROVIDER_ID_FOR_ENTITY,
    failed: false,
    replacesTheGrid: true,
    noAnswerIsPossible: true,
    ...NEITHER_ESCAPE,
  },
  noInstanceConnected: {
    sentence: NO_INSTANCE_CONNECTED,
    failed: false,
    replacesTheGrid: true,
    noAnswerIsPossible: true,
    ...NEITHER_ESCAPE,
  },
  // The one state a reader clears by adding the entity: Whisparr lists scenes only for an entity it
  // holds, so nothing else here can produce a list.
  entityNotInWhisparr: {
    sentence: ENTITY_NOT_IN_WHISPARR,
    failed: false,
    replacesTheGrid: true,
    noAnswerIsPossible: false,
    clearFiltersIsOffered: false,
    clearSearchIsOffered: false,
    addIsOffered: true,
  },
  whisparrCatalogueNotRead: {
    sentence: WHISPARR_CATALOGUE_NOT_READ,
    failed: true,
    replacesTheGrid: true,
    noAnswerIsPossible: false,
    ...NEITHER_ESCAPE,
  },
  // Whisparr answers the same list again, so reading again cannot clear it.
  whisparrCatalogueTooLarge: {
    sentence: WHISPARR_CATALOGUE_TOO_LARGE,
    failed: true,
    replacesTheGrid: true,
    noAnswerIsPossible: true,
    ...NEITHER_ESCAPE,
  },
  whisparrExclusionsNotRead: {
    sentence: WHISPARR_EXCLUSIONS_NOT_READ,
    failed: false,
    // Stated above the cards, not in their place: the catalogue was read and only the exclusion
    // subtraction was lost, so the list is still worth showing with what is wrong with it said.
    replacesTheGrid: false,
    noAnswerIsPossible: false,
    ...NEITHER_ESCAPE,
  },
  readIsStale: {
    sentence: `${READ_IS_STALE} ${SELECT_REFRESH_TO_TRY_AGAIN}`,
    failed: false,
    replacesTheGrid: false,
    noAnswerIsPossible: false,
    ...NEITHER_ESCAPE,
  },
};

export interface MissingGridSituation {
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

/**
 * Which reason `situation` is in, or null where the cards themselves are the answer.
 *
 * Null covers both a first read still in flight and a page of cards with nothing to say about it.
 * `statedByTheNotice` is an empty list whose reason is the notice above the grid, so the grid is not
 * drawn at all.
 */
export function deriveGridState(situation: MissingGridSituation): MissingGridAnswer | null {
  const { read, view } = situation;

  if (read.failed) {
    if (situation.readRefused) return "listNotPermitted";
    return read.hasContent ? "readIsStale" : "listNotLoaded";
  }
  if (view === null) {
    return null;
  }

  const refused = statedRefusal(view);
  if (refused !== null) return refused;

  // Owned and excluded scenes are subtracted before paging, so an empty page in a list that still
  // holds scenes is a page past the end, and the tab moves to the last page. Every empty-list
  // reason would contradict the stated size.
  if (view.cards.length > 0 || view.catalogueSize > 0) return null;
  return emptyListReason(view, situation);
}

function statedRefusal({ refusal, cards }: MissingPageView): MissingGridStateKind | null {
  switch (refusal) {
    case "none":
      return null;
    // Stated above the cards, so it is only the answer while there are cards.
    case "whisparrExclusionsNotRead":
      return cards.length > 0 ? refusal : null;
    default:
      return refusal;
  }
}

function emptyListReason(
  view: MissingPageView,
  situation: MissingGridSituation,
): MissingGridAnswer {
  if (situation.filtersActive) {
    return "noScenesMatchTheseFilters";
  }
  if (situation.searchActive) {
    return "noTitlesMatch";
  }
  // A source counting nothing for an entity it has an id for most often means the id names the
  // wrong entity, and claiming the reader owns everything would hide that.
  if (view.providerCatalogueCount === 0) {
    return "sourceListsNoScenes";
  }
  // Whisparr excludes every scene a new-releases-only entity released before its date, so the list
  // holds only what came out since.
  if (situation.entity?.scope === "futureScenes") {
    return "onlyNewReleasesFollowed";
  }
  // Whisparr adds a newly monitored entity's scenes over the following minutes, so an empty list
  // before it catches up says nothing about ownership.
  switch (catalogueGap(view, situation.entity, situation.arrival)?.cause) {
    case "notAsked":
    case "adding":
      return "statedByTheNotice";
    case "canStillGrow":
      return situation.arrival?.settled === true ? "scenesNotAddedYet" : "scenesCanStillArrive";
    case "stopped":
    case undefined:
      break;
  }
  if (view.excludedCount > 0) {
    return "nothingMissingButExcluded";
  }
  return view.providerCatalogueCount !== null &&
    view.instanceCatalogueCount >= view.providerCatalogueCount
    ? "nothingMissing"
    : "nothingWhisparrListsIsMissing";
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

export function layoutFor(kind: MissingGridAnswer | null): MissingLayout {
  switch (kind) {
    case null:
      return "list";
    case "noInstanceConnected":
    case "listNotPermitted":
      return "reasonAlone";
    case "entityNotInWhisparr":
    case "statedByTheNotice":
      return "noListYet";
    default:
      return STATES[kind].noAnswerIsPossible ? "refreshOnly" : "list";
  }
}

/**
 * What `kind` states and offers.
 *
 * @param gap how far Whisparr's list falls short of the source's, which `scenesCanStillArrive` states
 *   in its sentence
 */
export function describeGridState(
  kind: MissingGridStateKind,
  gap: CatalogueGap | null = null,
): MissingGridState {
  return kind !== "scenesCanStillArrive" || gap?.counted == null
    ? STATES[kind]
    : { ...STATES[kind], sentence: catalogueCanStillGrow(gap.listed, gap.counted) };
}

/**
 * Why the list was not read, where a new read can answer and the search and the filters stay, or
 * null.
 */
export function listNotReadSentence(kind: MissingGridAnswer | null): string | null {
  if (kind === null || kind === "statedByTheNotice" || layoutFor(kind) !== "list") return null;
  return STATES[kind].failed ? STATES[kind].sentence : null;
}

/** Fills every `{provider}` and `{entity}` placeholder of a sentence. */
export function fillNames(sentence: string, provider: string, entity: string): string {
  return sentence.replaceAll("{provider}", provider).replaceAll("{entity}", entity);
}
