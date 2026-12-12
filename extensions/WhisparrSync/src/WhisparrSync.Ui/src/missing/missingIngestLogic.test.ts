import { describe, expect, it } from "vitest";

import {
  catalogueGap,
  keepsRereading,
  watchArrival,
  type ArrivalWatch,
} from "./missingIngestLogic";

const ARRIVING = { instanceCatalogueCount: 340, providerCatalogueCount: 1205 };

// One read every 15 seconds, the pace the tab reads at on its own.
function readsAnswering(...counts: number[]): ArrivalWatch | null {
  return readsLandingEvery(15_000, ...counts);
}

function readsLandingEvery(ms: number, ...counts: number[]): ArrivalWatch | null {
  return counts.reduce<ArrivalWatch | null>(
    (watch, listed, read) => watchArrival(watch, listed, read * ms),
    null,
  );
}

describe("whether Whisparr is still building the entity's catalogue", () => {
  it("names both figures while it lists fewer than the source counts", () => {
    expect(catalogueGap(ARRIVING, "allScenes", null)).toEqual({
      listed: 340,
      counted: 1205,
      settled: false,
    });
  });

  it("says nothing where the source answered no figure", () => {
    expect(
      catalogueGap(
        { instanceCatalogueCount: 340, providerCatalogueCount: null },
        "allScenes",
        null,
      ),
    ).toBeNull();
  });

  it("says nothing where the source counts nothing", () => {
    expect(
      catalogueGap({ instanceCatalogueCount: 0, providerCatalogueCount: 0 }, "allScenes", null),
    ).toBeNull();
  });

  it("says nothing under new releases only, whose older scenes Whisparr excludes", () => {
    expect(
      catalogueGap(
        { instanceCatalogueCount: 0, providerCatalogueCount: 3806 },
        "futureScenes",
        null,
      ),
    ).toBeNull();
  });

  it("says nothing before the scope has been read", () => {
    expect(catalogueGap(ARRIVING, undefined, null)).toBeNull();
  });

  it("says nothing once Whisparr lists at least what the source counts", () => {
    expect(
      catalogueGap(
        { instanceCatalogueCount: 1205, providerCatalogueCount: 1205 },
        "allScenes",
        null,
      ),
    ).toBeNull();
    expect(
      catalogueGap(
        { instanceCatalogueCount: 1210, providerCatalogueCount: 1205 },
        "allScenes",
        null,
      ),
    ).toBeNull();
  });
});

describe("when Whisparr has stopped adding scenes", () => {
  it("takes the gap as settled once the count has held for two minutes", () => {
    const watch = readsAnswering(100, 340, 340, 340, 340, 340, 340, 340, 340, 340);

    expect(catalogueGap(ARRIVING, "allScenes", watch)?.settled).toBe(true);
    expect(keepsRereading(ARRIVING, "allScenes", watch)).toBe(false);
  });

  it("keeps reading while the count has held for less than that", () => {
    const watch = readsAnswering(340, 340, 340, 340, 340, 340, 340, 340);

    expect(catalogueGap(ARRIVING, "allScenes", watch)?.settled).toBe(false);
    expect(keepsRereading(ARRIVING, "allScenes", watch)).toBe(true);
  });

  // Page turns and filter changes land reads too, far closer together than the tab's own.
  it("keeps reading however many reads land within that time", () => {
    const watch = readsLandingEvery(1_000, ...Array<number>(30).fill(340));

    expect(catalogueGap(ARRIVING, "allScenes", watch)?.settled).toBe(false);
    expect(keepsRereading(ARRIVING, "allScenes", watch)).toBe(true);
  });

  it("starts counting again when the count moves", () => {
    const watch = readsAnswering(340, 340, 340, 340, 340, 340, 340, 340, 340, 600);

    expect(watch).toEqual({ listed: 600, listedSince: 135_000, settled: false });
  });

  it("stops reading at a count that sits at zero, and still says scenes are arriving", () => {
    const empty = { instanceCatalogueCount: 0, providerCatalogueCount: 1205 };
    const watch = readsAnswering(0, 0, 0, 0, 0, 0, 0, 0, 0);

    expect(keepsRereading(empty, "allScenes", watch)).toBe(false);
    expect(catalogueGap(empty, "allScenes", watch)?.settled).toBe(false);
  });

  it("reads nothing again where there is no gap to close", () => {
    expect(
      keepsRereading(
        { instanceCatalogueCount: 1205, providerCatalogueCount: 1205 },
        "allScenes",
        null,
      ),
    ).toBe(false);
  });
});
