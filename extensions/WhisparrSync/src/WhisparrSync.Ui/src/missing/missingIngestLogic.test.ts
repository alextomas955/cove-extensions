import { describe, expect, it } from "vitest";

import {
  catalogueGap,
  keepsRereading,
  watchArrival,
  type ArrivalWatch,
  type EntityCatalogueReading,
} from "./missingIngestLogic";

const ARRIVING = { instanceCatalogueCount: 340, providerCatalogueCount: 1205 };

const ALL_SCENES: EntityCatalogueReading = { scope: "allScenes", readsCatalogue: true };
const NEW_RELEASES: EntityCatalogueReading = { scope: "futureScenes", readsCatalogue: true };
const NEVER_READ: EntityCatalogueReading = { scope: null, readsCatalogue: false };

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
    expect(catalogueGap(ARRIVING, ALL_SCENES, null)).toEqual({
      listed: 340,
      counted: 1205,
      cause: "arriving",
    });
  });

  it("says Whisparr was never asked, and stops rereading, for an entity whose list it never reads", () => {
    expect(catalogueGap(ARRIVING, NEVER_READ, null)?.cause).toBe("neverRead");
    expect(keepsRereading(ARRIVING, NEVER_READ, null)).toBe(false);
  });

  it("says nothing where the source answered no figure", () => {
    expect(
      catalogueGap({ instanceCatalogueCount: 340, providerCatalogueCount: null }, ALL_SCENES, null),
    ).toBeNull();
  });

  it("says nothing where the source counts nothing", () => {
    expect(
      catalogueGap({ instanceCatalogueCount: 0, providerCatalogueCount: 0 }, ALL_SCENES, null),
    ).toBeNull();
  });

  it("says nothing under new releases only, whose older scenes Whisparr excludes", () => {
    expect(
      catalogueGap({ instanceCatalogueCount: 0, providerCatalogueCount: 3806 }, NEW_RELEASES, null),
    ).toBeNull();
  });

  it("says nothing before the scope has been read", () => {
    expect(catalogueGap(ARRIVING, undefined, null)).toBeNull();
  });

  it("says nothing once Whisparr lists at least what the source counts", () => {
    expect(
      catalogueGap(
        { instanceCatalogueCount: 1205, providerCatalogueCount: 1205 },
        ALL_SCENES,
        null,
      ),
    ).toBeNull();
    expect(
      catalogueGap(
        { instanceCatalogueCount: 1210, providerCatalogueCount: 1205 },
        ALL_SCENES,
        null,
      ),
    ).toBeNull();
  });
});

describe("when Whisparr has stopped adding scenes", () => {
  it("takes the gap as settled once the count has held for two minutes", () => {
    const watch = readsAnswering(100, 340, 340, 340, 340, 340, 340, 340, 340, 340);

    expect(catalogueGap(ARRIVING, ALL_SCENES, watch)?.cause).toBe("stopped");
    expect(keepsRereading(ARRIVING, ALL_SCENES, watch)).toBe(false);
  });

  it("keeps reading while the count has held for less than that", () => {
    const watch = readsAnswering(340, 340, 340, 340, 340, 340, 340, 340);

    expect(catalogueGap(ARRIVING, ALL_SCENES, watch)?.cause).toBe("arriving");
    expect(keepsRereading(ARRIVING, ALL_SCENES, watch)).toBe(true);
  });

  // Page turns and filter changes land reads too, far closer together than the tab's own.
  it("keeps reading however many reads land within that time", () => {
    const watch = readsLandingEvery(1_000, ...Array<number>(30).fill(340));

    expect(catalogueGap(ARRIVING, ALL_SCENES, watch)?.cause).toBe("arriving");
    expect(keepsRereading(ARRIVING, ALL_SCENES, watch)).toBe(true);
  });

  it("starts counting again when the count moves", () => {
    const watch = readsAnswering(340, 340, 340, 340, 340, 340, 340, 340, 340, 600);

    expect(watch).toEqual({ listed: 600, listedSince: 135_000, settled: false });
  });

  it("stops reading at a count that sits at zero, and still says scenes are arriving", () => {
    const empty = { instanceCatalogueCount: 0, providerCatalogueCount: 1205 };
    const watch = readsAnswering(0, 0, 0, 0, 0, 0, 0, 0, 0);

    expect(keepsRereading(empty, ALL_SCENES, watch)).toBe(false);
    expect(catalogueGap(empty, ALL_SCENES, watch)?.cause).toBe("arriving");
  });

  it("reads nothing again where there is no gap to close", () => {
    expect(
      keepsRereading(
        { instanceCatalogueCount: 1205, providerCatalogueCount: 1205 },
        ALL_SCENES,
        null,
      ),
    ).toBe(false);
  });
});
