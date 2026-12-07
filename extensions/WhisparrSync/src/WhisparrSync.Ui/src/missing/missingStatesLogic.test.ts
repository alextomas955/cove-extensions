import { describe, expect, it } from "vitest";

import {
  EVERY_SCENE_ON_THIS_PAGE_IS_OWNED,
  NOTHING_MISSING,
  NO_INSTANCE_CONNECTED,
  NO_METADATA_PROVIDER_CONFIGURED,
  NO_PROVIDER_ID_FOR_ENTITY,
  NO_SCENES_MATCH_THESE_FILTERS,
  NO_SCENES_WITHOUT_SUB_STUDIOS,
  NO_TITLES_MATCH,
  ONLY_NEW_RELEASES_FOLLOWED,
  PROVIDER_UNREACHABLE,
  READ_IS_STALE,
  SCENES_STILL_ARRIVING,
  WHISPARR_EXCLUSIONS_NOT_READ,
} from "../common/ui/copy";
import type { MissingCard, MissingPageView, MissingRefusalKind } from "../wire";
import {
  deriveGridState,
  describeGridState,
  type MissingGridSituation,
  type MissingGridStateKind,
} from "./missingStatesLogic";

// Transcribed by hand from the union. A list read off the module's own table would always agree.
const MISSING_GRID_STATE_KINDS: readonly MissingGridStateKind[] = [
  "nothingMissing",
  "scenesStillArriving",
  "onlyNewReleasesFollowed",
  "everySceneOnThisPageIsOwned",
  "noScenesWithoutSubStudios",
  "noScenesMatchTheseFilters",
  "noTitlesMatch",
  "providerUnreachable",
  "noMetadataProviderConfigured",
  "noProviderIdForEntity",
  "noInstanceConnected",
  "entityNotInWhisparr",
  "whisparrCatalogueNotRead",
  "whisparrExclusionsNotRead",
  "readIsStale",
];

const CARD: MissingCard = {
  providerSceneId: "9d1f0e5c-0000-4000-8000-000000000001",
  title: "A scene the library does not hold",
  releaseDate: "2019-04-02",
  coverUrl: null,
  sceneUrl: null,
  studioName: "Brazzers Exxtra",
  description: null,
  performers: [],
  tags: [],
  performerCount: 0,
  tagCount: 0,
  state: "notAdded",
};

function pageOf(cards: MissingCard[], refusal: MissingRefusalKind): MissingPageView {
  return {
    cards,
    catalogueSize: cards.length,
    sizeIsLowerBound: false,
    instanceCatalogueCount: 0,
    providerCatalogueCount: null,
    page: 1,
    perPage: 40,
    lastPage: 1,
    rangeFrom: cards.length === 0 ? 0 : 1,
    rangeTo: cards.length,
    refusal,
    facets: [],
    sorts: [],
    sortInForce: null,
    providerName: "a source",
  };
}

function situation(over: Partial<MissingGridSituation> = {}): MissingGridSituation {
  return {
    read: { reading: false, failed: false, hasContent: true },
    view: pageOf([], "none"),
    filtersActive: false,
    searchActive: false,
    subStudioContentIsExcluded: false,
    scope: "allScenes",
    ...over,
  };
}

describe("every situation the grid cannot show cards in says which one it is", () => {
  it("says the catalogue is fully owned when the read succeeded and nothing narrows it", () => {
    const kind = deriveGridState(situation());

    expect(kind).toBe("nothingMissing");
    expect(describeGridState("nothingMissing").sentence).toBe(NOTHING_MISSING);
    expect(describeGridState("nothingMissing").refreshIsOffered).toBe(false);
  });

  it("says the scenes sit under the sub-studios when a studio was read without them", () => {
    const kind = deriveGridState(situation({ subStudioContentIsExcluded: true }));

    expect(kind).toBe("noScenesWithoutSubStudios");
    expect(describeGridState("noScenesWithoutSubStudios").sentence).toBe(
      NO_SCENES_WITHOUT_SUB_STUDIOS,
    );
    expect(describeGridState("noScenesWithoutSubStudios").refreshIsOffered).toBe(false);
  });

  it("says this page was owned, not that the catalogue is empty, when a size is still stated", () => {
    // Owned scenes are removed after a page arrives and a page is never topped back up, so a
    // page can empty while later pages still hold scenes. Every other empty reason claims the
    // catalogue itself is empty, which the size beside the grid contradicts.
    const emptyPageOfALargeCatalogue = { ...pageOf([], "none"), catalogueSize: 665, lastPage: 17 };

    for (const narrowing of [
      { subStudioContentIsExcluded: true },
      { subStudioContentIsExcluded: false },
    ]) {
      const kind = deriveGridState(situation({ view: emptyPageOfALargeCatalogue, ...narrowing }));

      expect(kind).toBe("everySceneOnThisPageIsOwned");
      const sentence = describeGridState("everySceneOnThisPageIsOwned").sentence;
      expect(sentence).toBe(EVERY_SCENE_ON_THIS_PAGE_IS_OWNED);
      expect(sentence).not.toBe(NO_SCENES_WITHOUT_SUB_STUDIOS);
      expect(sentence).not.toBe(NOTHING_MISSING);
    }
  });

  it("says Whisparr is still adding scenes, not that the reader owns them all, while it lists fewer than the source", () => {
    const justMonitored = {
      ...pageOf([], "none"),
      instanceCatalogueCount: 0,
      providerCatalogueCount: 3806,
    };

    for (const narrowing of [
      { subStudioContentIsExcluded: true },
      { subStudioContentIsExcluded: false },
    ]) {
      const kind = deriveGridState(situation({ view: justMonitored, ...narrowing }));

      expect(kind).toBe("scenesStillArriving");
    }
    expect(describeGridState("scenesStillArriving").sentence).toBe(SCENES_STILL_ARRIVING);
    expect(describeGridState("scenesStillArriving").refreshIsOffered).toBe(true);
  });

  it("says only new releases are followed, not that scenes are still arriving, under that scope", () => {
    const excludedBackCatalogue = {
      ...pageOf([], "none"),
      instanceCatalogueCount: 0,
      providerCatalogueCount: 3806,
    };

    const kind = deriveGridState(situation({ view: excludedBackCatalogue, scope: "futureScenes" }));

    expect(kind).toBe("onlyNewReleasesFollowed");
    expect(describeGridState("onlyNewReleasesFollowed").sentence).toBe(ONLY_NEW_RELEASES_FOLLOWED);
    expect(describeGridState("onlyNewReleasesFollowed").refreshIsOffered).toBe(false);
  });

  it("says the filters match nothing rather than that the reader owns everything", () => {
    const kind = deriveGridState(situation({ filtersActive: true }));

    expect(kind).toBe("noScenesMatchTheseFilters");
    expect(describeGridState(kind!).sentence).toBe(NO_SCENES_MATCH_THESE_FILTERS);
    expect(describeGridState("noScenesMatchTheseFilters").clearFiltersIsOffered).toBe(true);
    expect(describeGridState("noScenesMatchTheseFilters").refreshIsOffered).toBe(false);
  });

  it("says the search matches nothing, and offers a way to clear it", () => {
    const kind = deriveGridState(situation({ searchActive: true }));

    expect(kind).toBe("noTitlesMatch");
    expect(describeGridState("noTitlesMatch").sentence).toBe(NO_TITLES_MATCH);
    expect(describeGridState("noTitlesMatch").clearSearchIsOffered).toBe(true);
    expect(describeGridState("noTitlesMatch").refreshIsOffered).toBe(false);
  });

  it("offers a retry when the provider did not answer", () => {
    const kind = deriveGridState(situation({ view: pageOf([], "providerUnreachable") }));

    expect(kind).toBe("providerUnreachable");
    expect(describeGridState("providerUnreachable").sentence).toBe(PROVIDER_UNREACHABLE);
    expect(describeGridState("providerUnreachable").refreshIsOffered).toBe(true);
  });

  it("names the metadata source Cove has not been given", () => {
    const kind = deriveGridState(situation({ view: pageOf([], "noMetadataProviderConfigured") }));

    expect(kind).toBe("noMetadataProviderConfigured");
    expect(describeGridState("noMetadataProviderConfigured").sentence).toBe(
      NO_METADATA_PROVIDER_CONFIGURED,
    );
    expect(describeGridState("noMetadataProviderConfigured").refreshIsOffered).toBe(false);
  });

  it("says there is no catalogue to check when the entity carries no provider id", () => {
    const kind = deriveGridState(situation({ view: pageOf([], "noProviderIdForEntity") }));

    expect(kind).toBe("noProviderIdForEntity");
    expect(describeGridState("noProviderIdForEntity").sentence).toBe(NO_PROVIDER_ID_FOR_ENTITY);
    expect(describeGridState("noProviderIdForEntity").refreshIsOffered).toBe(false);
  });

  it("names the connection that is missing rather than leaving the grid blank", () => {
    const kind = deriveGridState(situation({ view: pageOf([], "noInstanceConnected") }));

    expect(kind).toBe("noInstanceConnected");
    expect(describeGridState("noInstanceConnected").sentence).toBe(NO_INSTANCE_CONNECTED);
    expect(describeGridState("noInstanceConnected").refreshIsOffered).toBe(false);
  });

  it("does not blame the sub-studios when nothing is connected", () => {
    // A studio read without its sub-studios and with no instance connected. Both are in force
    // and only one is the cause, so the sub-studio sentence is named as the string that must
    // not appear.
    const kind = deriveGridState(
      situation({
        view: pageOf([], "noInstanceConnected"),
        subStudioContentIsExcluded: true,
      }),
    );
    const stated = describeGridState(kind ?? "nothingMissing").sentence;

    expect(stated).not.toBe(NO_SCENES_WITHOUT_SUB_STUDIOS);
    expect(stated).toBe(NO_INSTANCE_CONNECTED);
  });

  it("keeps the list and says it is stale when a refresh failed over it", () => {
    const kind = deriveGridState(
      situation({
        read: { reading: false, failed: true, hasContent: true },
        view: pageOf([CARD], "none"),
      }),
    );

    expect(kind).toBe("readIsStale");
    expect(describeGridState("readIsStale").sentence).toBe(READ_IS_STALE);
    expect(describeGridState("readIsStale").refreshIsOffered).toBe(true);
    expect(describeGridState("readIsStale").replacesTheGrid).toBe(false);
  });

  it("replaces the grid when the first read failed with nothing on screen", () => {
    const kind = deriveGridState(
      situation({ read: { reading: false, failed: true, hasContent: false }, view: null }),
    );

    expect(kind).toBe("providerUnreachable");
    expect(describeGridState("providerUnreachable").replacesTheGrid).toBe(true);
  });

  it("states nothing while the first read is still in flight", () => {
    expect(
      deriveGridState(
        situation({ read: { reading: true, failed: false, hasContent: false }, view: null }),
      ),
    ).toBeNull();
  });

  it("states nothing when the page carries cards and the read was whole", () => {
    expect(deriveGridState(situation({ view: pageOf([CARD], "none") }))).toBeNull();
  });
});

describe("the exclusion list that did not arrive", () => {
  const stated = deriveGridState(situation({ view: pageOf([CARD], "whisparrExclusionsNotRead") }));

  // The catalogue was read and only the subtraction was lost, so the list is worth showing with
  // what is wrong with it said above it.
  it("keeps the list on screen and states the reason above it", () => {
    expect(stated).toBe("whisparrExclusionsNotRead");
    expect(describeGridState(stated!).replacesTheGrid).toBe(false);
  });

  it("offers a retry, because the list may arrive whole on the next ask", () => {
    expect(describeGridState("whisparrExclusionsNotRead").refreshIsOffered).toBe(true);
    expect(describeGridState("whisparrExclusionsNotRead").sentence).toBe(
      WHISPARR_EXCLUSIONS_NOT_READ,
    );
  });

  it("states the empty reason instead when the page carries no card", () => {
    expect(deriveGridState(situation({ view: pageOf([], "whisparrExclusionsNotRead") }))).toBe(
      "nothingMissing",
    );
  });
});

describe("the vocabulary itself", () => {
  it("states a sentence for every kind", () => {
    for (const kind of MISSING_GRID_STATE_KINDS) {
      expect(describeGridState(kind).sentence, kind).not.toBe("");
    }
  });

  // Named one by one rather than matched on the name: a kind is stated above the cards only when a
  // page of cards can exist alongside it, which is a fact about the kind and not about its spelling.
  it("never both replaces the grid and keeps cards", () => {
    const statedAboveCards = new Set(["readIsStale", "whisparrExclusionsNotRead"]);

    for (const kind of MISSING_GRID_STATE_KINDS) {
      const state = describeGridState(kind);
      expect(state.replacesTheGrid, kind).toBe(!statedAboveCards.has(kind));
    }
  });

  it("offers an escape only where one would clear the reason", () => {
    for (const kind of MISSING_GRID_STATE_KINDS) {
      const state = describeGridState(kind);
      expect(state.clearFiltersIsOffered && state.clearSearchIsOffered, kind).toBe(false);
    }
  });
});
