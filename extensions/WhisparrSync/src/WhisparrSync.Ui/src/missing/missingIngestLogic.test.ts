import { describe, expect, it } from "vitest";

import {
  catalogueGap,
  keepsRereading,
  watchArrival,
  type ArrivalWatch,
} from "./missingIngestLogic";

const ARRIVING = { instanceCatalogueCount: 340, providerCatalogueCount: 1205 };

function readsAnswering(...counts: number[]): ArrivalWatch | null {
  return counts.reduce<ArrivalWatch | null>(watchArrival, null);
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
  it("takes the gap as settled once eight reads after the first answer the same count", () => {
    const watch = readsAnswering(100, 340, 340, 340, 340, 340, 340, 340, 340, 340);

    expect(catalogueGap(ARRIVING, "allScenes", watch)?.settled).toBe(true);
    expect(keepsRereading(ARRIVING, "allScenes", watch)).toBe(false);
  });

  it("keeps reading while fewer reads than that agree", () => {
    const watch = readsAnswering(340, 340, 340, 340, 340, 340, 340, 340);

    expect(catalogueGap(ARRIVING, "allScenes", watch)?.settled).toBe(false);
    expect(keepsRereading(ARRIVING, "allScenes", watch)).toBe(true);
  });

  it("starts counting again when the count moves", () => {
    const watch = readsAnswering(340, 340, 340, 340, 340, 340, 340, 340, 340, 600);

    expect(watch).toEqual({ listed: 600, unchangedReads: 0 });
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
