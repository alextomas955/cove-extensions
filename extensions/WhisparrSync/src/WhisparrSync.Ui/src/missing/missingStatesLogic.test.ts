import { describe, expect, it } from "vitest";

import { missingCard, missingPage } from "../common/lib/testMissing";
import type { MissingCard, MissingPageView, MissingRefusalKind } from "../wire";
import { deriveGridState, type MissingGridSituation } from "./missingStatesLogic";

const CARD = missingCard();

function pageOf(cards: MissingCard[], refusal: MissingRefusalKind): MissingPageView {
  return missingPage({
    cards,
    catalogueSize: cards.length,
    rangeFrom: cards.length === 0 ? 0 : 1,
    rangeTo: cards.length,
    refusal,
  });
}

function situation(over: Partial<MissingGridSituation> = {}): MissingGridSituation {
  return {
    read: { reading: false, failed: false, hasContent: true },
    readRefused: false,
    view: pageOf([], "none"),
    filtersActive: false,
    searchActive: false,
    entity: { scope: "allScenes", readsCatalogue: true },
    arrival: null,
    ...over,
  };
}

describe("every situation the grid cannot show cards in says which one it is", () => {
  it("says every scene the source has is owned only where Whisparr lists as many", () => {
    const listing = { ...pageOf([], "none"), instanceCatalogueCount: 12 };

    expect(deriveGridState(situation({ view: { ...listing, providerCatalogueCount: 12 } }))).toBe(
      "nothingMissing",
    );
    expect(deriveGridState(situation({ view: listing }))).toBe("nothingWhisparrListsIsMissing");
  });

  it("does not claim the scenes Whisparr's exclusions took out are owned", () => {
    const excluded = {
      ...pageOf([], "none"),
      instanceCatalogueCount: 12,
      providerCatalogueCount: 12,
      excludedCount: 2,
    };

    expect(deriveGridState(situation({ view: excluded }))).toBe("nothingMissingButExcluded");
  });

  it("leaves an empty list to the notice above it while Whisparr was not asked or is adding", () => {
    const short = {
      ...pageOf([], "none"),
      instanceCatalogueCount: 2,
      providerCatalogueCount: 154,
    };

    expect(
      deriveGridState(situation({ view: short, entity: { scope: null, readsCatalogue: false } })),
    ).toBe("statedByTheNotice");
    expect(
      deriveGridState(
        situation({
          view: short,
          arrival: { listed: 2, listedSince: 0, asOf: 0, settled: false, adding: true },
        }),
      ),
    ).toBe("statedByTheNotice");
  });

  it("claims nothing for an empty page in a list that still holds scenes", () => {
    // A page past the end: every empty-list reason would contradict the size beside the grid.
    const pastTheEnd = { ...pageOf([], "none"), catalogueSize: 665, lastPage: 17 };

    expect(deriveGridState(situation({ view: pastTheEnd }))).toBeNull();
  });

  it("says Whisparr can still be adding scenes, not that the reader owns them all, while it lists fewer than the source", () => {
    const justMonitored = {
      ...pageOf([], "none"),
      instanceCatalogueCount: 0,
      providerCatalogueCount: 3806,
    };

    const kind = deriveGridState(situation({ view: justMonitored }));

    expect(kind).toBe("scenesCanStillArrive");
  });

  it("says the list is not added yet, not that it updates by itself, once Whisparr's count stopped at zero", () => {
    const neverImported = {
      ...pageOf([], "none"),
      instanceCatalogueCount: 0,
      providerCatalogueCount: 3806,
    };

    const kind = deriveGridState(
      situation({
        view: neverImported,
        arrival: { listed: 0, listedSince: 0, asOf: 0, settled: true, adding: false },
      }),
    );

    expect(kind).toBe("scenesNotAddedYet");
  });

  it("says the reader owns what Whisparr lists, not what the source lists, once Whisparr stopped short", () => {
    const stoppedShort = {
      ...pageOf([], "none"),
      instanceCatalogueCount: 40,
      providerCatalogueCount: 41,
    };

    const kind = deriveGridState(
      situation({
        view: stoppedShort,
        arrival: { listed: 40, listedSince: 0, asOf: 0, settled: true, adding: false },
      }),
    );

    expect(kind).toBe("nothingWhisparrListsIsMissing");
  });

  it("says the source lists no scenes, not that the reader owns them all, when it counts none", () => {
    const wrongLink = {
      ...pageOf([], "none"),
      instanceCatalogueCount: 0,
      providerCatalogueCount: 0,
    };

    expect(deriveGridState(situation({ view: wrongLink }))).toBe("sourceListsNoScenes");
    expect(
      deriveGridState(
        situation({ view: wrongLink, entity: { scope: "futureScenes", readsCatalogue: true } }),
      ),
    ).toBe("sourceListsNoScenes");
  });

  it("says only new releases are followed, not that scenes are still arriving, under that scope", () => {
    const excludedBackCatalogue = {
      ...pageOf([], "none"),
      instanceCatalogueCount: 0,
      providerCatalogueCount: 3806,
    };

    const kind = deriveGridState(
      situation({
        view: excludedBackCatalogue,
        entity: { scope: "futureScenes", readsCatalogue: true },
      }),
    );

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

  // Cove's own route failed, so the source was never asked and is not blamed.
  it("says the list was not loaded when the first read failed with nothing on screen", () => {
    const kind = deriveGridState(
      situation({ read: { reading: false, failed: true, hasContent: false }, view: null }),
    );

    expect(kind).toBe("listNotLoaded");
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
      "nothingWhisparrListsIsMissing",
    );
  });
});
