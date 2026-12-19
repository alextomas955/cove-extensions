/**
 * Which of the grid's stated reasons is in force, and what each one offers.
 *
 * A grid with no cards always names a cause, and only a cause a retry could clear offers one.
 */
import {
  catalogueNeverRead,
  ENTITY_NOT_IN_WHISPARR,
  MISSING_LIST_NOT_LOADED,
  NOTHING_MISSING,
  NOTHING_WHISPARR_LISTS_IS_MISSING,
  NO_INSTANCE_CONNECTED,
  NO_METADATA_PROVIDER_CONFIGURED,
  NO_PROVIDER_ID_FOR_ENTITY,
  NO_SCENES_MATCH_THESE_FILTERS,
  NO_TITLES_MATCH,
  ONLY_NEW_RELEASES_FOLLOWED,
  PROVIDER_UNREACHABLE,
  READ_IS_STALE,
  SCENES_NOT_ADDED_YET,
  scenesStillArriving,
  SOURCE_LISTS_NO_SCENES,
  WHISPARR_CATALOGUE_NOT_READ,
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
  | "sourceListsNoScenes"
  | "scenesStillArriving"
  | "scenesNotAddedYet"
  | "fullListNotRead"
  | "onlyNewReleasesFollowed"
  | "noScenesMatchTheseFilters"
  | "noTitlesMatch"
  | "listNotLoaded"
  | "providerUnreachable"
  | "noMetadataProviderConfigured"
  | "noProviderIdForEntity"
  | "noInstanceConnected"
  | "entityNotInWhisparr"
  | "whisparrCatalogueNotRead"
  | "whisparrExclusionsNotRead"
  | "readIsStale";

export interface MissingGridState {
  readonly sentence: string;
  /** Whether asking again could give a different answer. */
  readonly refreshIsOffered: boolean;
  /** The sentence stands in the grid's place rather than above a page of cards. */
  readonly replacesTheGrid: boolean;
  /** The reason is cleared by dropping the facet selections. */
  readonly clearFiltersIsOffered: boolean;
  /** The reason is cleared by dropping the title search. */
  readonly clearSearchIsOffered: boolean;
  /** The reason is cleared by adding the entity to Whisparr, which the surface offers. */
  readonly addIsOffered: boolean;
  /** The reason is cleared by asking Whisparr to list every scene of the entity. */
  readonly listEveryIsOffered: boolean;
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
  listEveryIsOffered: false,
} as const;

// Total by type, so a kind added to the union fails this build.
const STATES: Record<MissingGridStateKind, MissingGridState> = {
  nothingMissing: {
    sentence: NOTHING_MISSING,
    refreshIsOffered: false,
    replacesTheGrid: true,
    noAnswerIsPossible: false,
    ...NEITHER_ESCAPE,
  },
  // Whisparr stopped short of the source's count, so the scenes it did not list are not owned.
  nothingWhisparrListsIsMissing: {
    sentence: NOTHING_WHISPARR_LISTS_IS_MISSING,
    refreshIsOffered: false,
    replacesTheGrid: true,
    noAnswerIsPossible: false,
    ...NEITHER_ESCAPE,
  },
  // Offers Refresh for after the link is corrected.
  sourceListsNoScenes: {
    sentence: SOURCE_LISTS_NO_SCENES,
    refreshIsOffered: true,
    replacesTheGrid: true,
    noAnswerIsPossible: false,
    ...NEITHER_ESCAPE,
  },
  // Stated with the gap's counts, which `describeGridState` fills in. The list is read again on an
  // interval while scenes arrive, so a Refresh would add nothing.
  scenesStillArriving: {
    sentence: "",
    refreshIsOffered: false,
    replacesTheGrid: true,
    noAnswerIsPossible: false,
    ...NEITHER_ESCAPE,
  },
  // The count stopped at zero, so the list is no longer read again on its own.
  scenesNotAddedYet: {
    sentence: SCENES_NOT_ADDED_YET,
    refreshIsOffered: true,
    replacesTheGrid: true,
    noAnswerIsPossible: false,
    ...NEITHER_ESCAPE,
  },
  // Stated with the gap's counts. Offers List every scene in place of a Refresh, which would answer
  // the same until Whisparr is asked for the rest.
  fullListNotRead: {
    sentence: "",
    refreshIsOffered: false,
    replacesTheGrid: true,
    noAnswerIsPossible: false,
    ...NEITHER_ESCAPE,
    listEveryIsOffered: true,
  },
  // The way out the sentence names starts with a change of scope, which takes the tab out of this
  // state. Until then a read answers the same.
  onlyNewReleasesFollowed: {
    sentence: ONLY_NEW_RELEASES_FOLLOWED,
    refreshIsOffered: false,
    replacesTheGrid: true,
    noAnswerIsPossible: false,
    ...NEITHER_ESCAPE,
  },
  noScenesMatchTheseFilters: {
    sentence: NO_SCENES_MATCH_THESE_FILTERS,
    refreshIsOffered: false,
    replacesTheGrid: true,
    noAnswerIsPossible: false,
    clearFiltersIsOffered: true,
    clearSearchIsOffered: false,
    addIsOffered: false,
    listEveryIsOffered: false,
  },
  noTitlesMatch: {
    sentence: NO_TITLES_MATCH,
    refreshIsOffered: false,
    replacesTheGrid: true,
    noAnswerIsPossible: false,
    clearFiltersIsOffered: false,
    clearSearchIsOffered: true,
    addIsOffered: false,
    listEveryIsOffered: false,
  },
  // Cove's own route did not answer, so the metadata source was never asked.
  listNotLoaded: {
    sentence: MISSING_LIST_NOT_LOADED,
    refreshIsOffered: true,
    replacesTheGrid: true,
    noAnswerIsPossible: false,
    ...NEITHER_ESCAPE,
  },
  providerUnreachable: {
    sentence: PROVIDER_UNREACHABLE,
    refreshIsOffered: true,
    replacesTheGrid: true,
    noAnswerIsPossible: false,
    ...NEITHER_ESCAPE,
  },
  noMetadataProviderConfigured: {
    sentence: NO_METADATA_PROVIDER_CONFIGURED,
    refreshIsOffered: false,
    replacesTheGrid: true,
    noAnswerIsPossible: true,
    ...NEITHER_ESCAPE,
  },
  noProviderIdForEntity: {
    sentence: NO_PROVIDER_ID_FOR_ENTITY,
    refreshIsOffered: false,
    replacesTheGrid: true,
    noAnswerIsPossible: true,
    ...NEITHER_ESCAPE,
  },
  noInstanceConnected: {
    sentence: NO_INSTANCE_CONNECTED,
    refreshIsOffered: false,
    replacesTheGrid: true,
    noAnswerIsPossible: true,
    ...NEITHER_ESCAPE,
  },
  // The one state a reader clears by adding the entity: Whisparr lists scenes only for an entity it
  // holds, so nothing else here can produce a list.
  entityNotInWhisparr: {
    sentence: ENTITY_NOT_IN_WHISPARR,
    refreshIsOffered: false,
    replacesTheGrid: true,
    noAnswerIsPossible: false,
    clearFiltersIsOffered: false,
    clearSearchIsOffered: false,
    addIsOffered: true,
    listEveryIsOffered: false,
  },
  whisparrCatalogueNotRead: {
    sentence: WHISPARR_CATALOGUE_NOT_READ,
    refreshIsOffered: true,
    replacesTheGrid: true,
    noAnswerIsPossible: false,
    ...NEITHER_ESCAPE,
  },
  whisparrExclusionsNotRead: {
    sentence: WHISPARR_EXCLUSIONS_NOT_READ,
    refreshIsOffered: true,
    // Stated above the cards, not in their place: the catalogue was read and only the exclusion
    // subtraction was lost, so the list is still worth showing with what is wrong with it said.
    replacesTheGrid: false,
    noAnswerIsPossible: false,
    ...NEITHER_ESCAPE,
  },
  readIsStale: {
    sentence: READ_IS_STALE,
    refreshIsOffered: true,
    replacesTheGrid: false,
    noAnswerIsPossible: false,
    ...NEITHER_ESCAPE,
  },
};

export interface MissingGridSituation {
  readonly read: AsyncRead;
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
 */
export function deriveGridState(situation: MissingGridSituation): MissingGridStateKind | null {
  const { read, view } = situation;

  if (read.failed) {
    return read.hasContent ? "readIsStale" : "listNotLoaded";
  }
  if (view === null) {
    return null;
  }

  switch (view.refusal) {
    case "noMetadataProviderConfigured":
      return "noMetadataProviderConfigured";
    case "noProviderIdForEntity":
      return "noProviderIdForEntity";
    case "noInstanceConnected":
      return "noInstanceConnected";
    case "providerUnreachable":
      return "providerUnreachable";
    case "entityNotInWhisparr":
      return "entityNotInWhisparr";
    case "whisparrCatalogueNotRead":
      return "whisparrCatalogueNotRead";
    case "whisparrExclusionsNotRead":
      // Stated above the cards, so it is only the answer while there are cards.
      if (view.cards.length > 0) {
        return view.refusal;
      }
      break;
    case "none":
      break;
  }

  if (view.cards.length > 0) {
    return null;
  }
  // Owned and excluded scenes are subtracted before paging, so an empty page in a list that still
  // holds scenes is a page past the end, and the tab moves to the last page. Every empty-list
  // reason below would contradict the stated size.
  if (view.catalogueSize > 0) {
    return null;
  }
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
    case "neverRead":
      return "fullListNotRead";
    case "stopped":
      return "nothingWhisparrListsIsMissing";
    case "arriving":
      return situation.arrival?.settled === true ? "scenesNotAddedYet" : "scenesStillArriving";
    case undefined:
      return "nothingMissing";
  }
}

const GAP_SENTENCE: Partial<
  Record<MissingGridStateKind, (listed: number, counted: number) => string>
> = {
  scenesStillArriving,
  fullListNotRead: catalogueNeverRead,
};

/**
 * What `kind` states and offers.
 *
 * @param gap how far Whisparr's list falls short of the source's, which the two states a gap puts
 *   the grid in state in their sentence
 */
export function describeGridState(
  kind: MissingGridStateKind,
  gap: CatalogueGap | null = null,
): MissingGridState {
  const counted = GAP_SENTENCE[kind];
  return counted === undefined || gap === null
    ? STATES[kind]
    : { ...STATES[kind], sentence: counted(gap.listed, gap.counted) };
}

/** Fills every `{provider}` and `{entity}` placeholder of a sentence. */
export function fillNames(sentence: string, provider: string, entity: string): string {
  return sentence.replaceAll("{provider}", provider).replaceAll("{entity}", entity);
}
