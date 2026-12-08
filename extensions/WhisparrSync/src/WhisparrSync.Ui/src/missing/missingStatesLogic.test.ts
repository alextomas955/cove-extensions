import { describe, expect, it } from "vitest";

import type { MissingCard, MissingPageView, MissingRefusalKind } from "../wire";
import { deriveGridState, type MissingGridSituation } from "./missingStatesLogic";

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
    scope: "allScenes",
    ...over,
  };
}

describe("every situation the grid cannot show cards in says which one it is", () => {
  it("says the catalogue is fully owned when the read succeeded and nothing narrows it", () => {
    const kind = deriveGridState(situation());

    expect(kind).toBe("nothingMissing");
  });

  it("says this page was owned, not that the catalogue is empty, when a size is still stated", () => {
    // Owned scenes are removed after a page arrives and a page is never topped back up, so a
    // page can empty while later pages still hold scenes. Every other empty reason claims the
    // catalogue itself is empty, which the size beside the grid contradicts.
    const emptyPageOfALargeCatalogue = { ...pageOf([], "none"), catalogueSize: 665, lastPage: 17 };

    const kind = deriveGridState(situation({ view: emptyPageOfALargeCatalogue }));

    expect(kind).toBe("everySceneOnThisPageIsOwned");
  });

  it("says Whisparr is still adding scenes, not that the reader owns them all, while it lists fewer than the source", () => {
    const justMonitored = {
      ...pageOf([], "none"),
      instanceCatalogueCount: 0,
      providerCatalogueCount: 3806,
    };

    const kind = deriveGridState(situation({ view: justMonitored }));

    expect(kind).toBe("scenesStillArriving");
  });

  it("says only new releases are followed, not that scenes are still arriving, under that scope", () => {
    const excludedBackCatalogue = {
      ...pageOf([], "none"),
      instanceCatalogueCount: 0,
      providerCatalogueCount: 3806,
    };

    const kind = deriveGridState(situation({ view: excludedBackCatalogue, scope: "futureScenes" }));

    expect(kind).toBe("onlyNewReleasesFollowed");
  });

  it("says the filters match nothing rather than that the reader owns everything", () => {
    const kind = deriveGridState(situation({ filtersActive: true }));

    expect(kind).toBe("noScenesMatchTheseFilters");
  });

  it("says the search matches nothing", () => {
    const kind = deriveGridState(situation({ searchActive: true }));

    expect(kind).toBe("noTitlesMatch");
  });

  it("names the provider as unreachable when it did not answer", () => {
    const kind = deriveGridState(situation({ view: pageOf([], "providerUnreachable") }));

    expect(kind).toBe("providerUnreachable");
  });

  it("names the metadata source Cove has not been given", () => {
    const kind = deriveGridState(situation({ view: pageOf([], "noMetadataProviderConfigured") }));

    expect(kind).toBe("noMetadataProviderConfigured");
  });

  it("says there is no catalogue to check when the entity carries no provider id", () => {
    const kind = deriveGridState(situation({ view: pageOf([], "noProviderIdForEntity") }));

    expect(kind).toBe("noProviderIdForEntity");
  });

  it("names the connection that is missing rather than leaving the grid blank", () => {
    const kind = deriveGridState(situation({ view: pageOf([], "noInstanceConnected") }));

    expect(kind).toBe("noInstanceConnected");
  });

  it("says the read is stale when a refresh failed over a list on screen", () => {
    const kind = deriveGridState(
      situation({
        read: { reading: false, failed: true, hasContent: true },
        view: pageOf([CARD], "none"),
      }),
    );

    expect(kind).toBe("readIsStale");
  });

  it("names the provider as unreachable when the first read failed with nothing on screen", () => {
    const kind = deriveGridState(
      situation({ read: { reading: false, failed: true, hasContent: false }, view: null }),
    );

    expect(kind).toBe("providerUnreachable");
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
  it("states the reason while the page carries cards", () => {
    expect(stated).toBe("whisparrExclusionsNotRead");
  });

  it("states the empty reason instead when the page carries no card", () => {
    expect(deriveGridState(situation({ view: pageOf([], "whisparrExclusionsNotRead") }))).toBe(
      "nothingMissing",
    );
  });
});
