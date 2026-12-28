import { describe, expect, it } from "vitest";

import {
  catalogueGap,
  keepsRereading,
  watchArrival,
  watchFromAsk,
  type ArrivalWatch,
  type EntityCatalogueReading,
} from "./catalogueGapLogic";

function figures(instanceCatalogueCount: number, providerCatalogueCount: number | null) {
  return {
    refusal: "none",
    instanceCatalogueCount,
    providerCatalogueCount,
    onlyExcludedAreUnlisted: false,
  } as const;
}

const SHORT = figures(340, 1205);

const ALL_SCENES: EntityCatalogueReading = {
  kind: "studio",
  scope: "allScenes",
  readsCatalogue: true,
};
const NEW_RELEASES: EntityCatalogueReading = {
  kind: "studio",
  scope: "futureScenes",
  readsCatalogue: true,
};
const NOT_ASKED: EntityCatalogueReading = { kind: "studio", scope: null, readsCatalogue: false };

// The pace the tab reads at on its own.
function readsAnswering(...counts: number[]): ArrivalWatch | null {
  return readsLandingEvery(15_000, ...counts);
}

function readsLandingEvery(ms: number, ...counts: number[]): ArrivalWatch | null {
  return counts.reduce<ArrivalWatch | null>(
    (watch, listed, read) => watchArrival(watch, figures(listed, null), read * ms),
    null,
  );
}

describe("why Whisparr's list is short of the source's", () => {
  it("names both figures while it lists fewer than the source counts", () =>
    expect(catalogueGap(SHORT, ALL_SCENES, null)).toEqual({
      listed: 340,
      counted: 1205,
      cause: "canStillGrow",
    }));

  it("says Whisparr was not asked, and stops rereading, for an entity it does not read the scenes of", () => {
    expect(catalogueGap(SHORT, NOT_ASKED, null)?.cause).toBe("notAsked");
    expect(catalogueGap(figures(2, null), NOT_ASKED, null)?.cause).toBe("notAsked");
    expect(keepsRereading(SHORT, NOT_ASKED, null)).toBe(false);
  });

  // A refused page counts nothing on either side, which would read as an incomplete list of none.
  it("says nothing on a refused page, whose own reason stands", () => {
    const refused = { ...figures(0, null), refusal: "whisparrCatalogueTooLarge" } as const;

    expect(catalogueGap(refused, NOT_ASKED, null)).toBeNull();
    expect(
      catalogueGap({ ...SHORT, refusal: "whisparrExclusionsNotRead" }, NOT_ASKED, null)?.cause,
    ).toBe("notAsked");
  });

  it("says nothing, and stops rereading, once only excluded scenes are absent", () => {
    const complete = { ...figures(40, 41), onlyExcludedAreUnlisted: true };

    expect(catalogueGap(complete, ALL_SCENES, null)).toBeNull();
    expect(catalogueGap(complete, NOT_ASKED, null)).toBeNull();
    expect(keepsRereading(complete, ALL_SCENES, null)).toBe(false);
  });

  it("says nothing where the source answered no figure", () =>
    expect(catalogueGap(figures(340, null), ALL_SCENES, null)).toBeNull());

  it("says nothing where the source counts nothing", () =>
    expect(catalogueGap(figures(0, 0), ALL_SCENES, null)).toBeNull());

  it("says nothing for a studio under new releases only, whose older scenes Whisparr excludes", () =>
    expect(catalogueGap(figures(0, 3806), NEW_RELEASES, null)).toBeNull());

  it("waits for the older scenes of a performer under new releases only, which Whisparr lists", () => {
    const performer = { ...NEW_RELEASES, kind: "performer" } as const;

    expect(catalogueGap(figures(0, 2), performer, null)?.cause).toBe("canStillGrow");
    expect(keepsRereading(figures(0, 2), performer, null)).toBe(true);
  });

  it("says nothing before the scope has been read, or where that read failed", () => {
    expect(catalogueGap(SHORT, undefined, null)).toBeNull();
    expect(catalogueGap(SHORT, { ...NOT_ASKED, readsCatalogue: null }, null)).toBeNull();
  });

  it("says nothing once Whisparr lists at least what the source counts", () => {
    expect(catalogueGap(figures(1205, 1205), ALL_SCENES, null)).toBeNull();
    expect(catalogueGap(figures(1210, 1205), ALL_SCENES, null)).toBeNull();
  });
});

describe("when Whisparr has stopped adding scenes", () => {
  it("takes the gap as settled once the count has held for two minutes", () => {
    const watch = readsAnswering(100, 340, 340, 340, 340, 340, 340, 340, 340, 340);

    expect(catalogueGap(SHORT, ALL_SCENES, watch)?.cause).toBe("stopped");
    expect(keepsRereading(SHORT, ALL_SCENES, watch)).toBe(false);
  });

  it("keeps reading while the count has held for less than that", () => {
    const watch = readsAnswering(340, 340, 340, 340, 340, 340, 340, 340);

    expect(catalogueGap(SHORT, ALL_SCENES, watch)?.cause).toBe("canStillGrow");
    expect(keepsRereading(SHORT, ALL_SCENES, watch)).toBe(true);
  });

  // Page turns and filter changes land reads too, far closer together than the tab's own.
  it("keeps reading however many reads land within that time", () => {
    const watch = readsLandingEvery(1_000, ...Array<number>(30).fill(340));

    expect(catalogueGap(SHORT, ALL_SCENES, watch)?.cause).toBe("canStillGrow");
    expect(keepsRereading(SHORT, ALL_SCENES, watch)).toBe(true);
  });

  it("starts counting again when the count moves", () => {
    const watch = readsAnswering(340, 340, 340, 340, 340, 340, 340, 340, 340, 600);

    expect(watch).toEqual({
      listed: 600,
      listedSince: 135_000,
      asOf: 135_000,
      settled: false,
      adding: true,
    });
  });

  it("stops reading at a count that sits at zero, and still says the list can grow", () => {
    const empty = figures(0, 1205);
    const watch = readsAnswering(0, 0, 0, 0, 0, 0, 0, 0, 0);

    expect(keepsRereading(empty, ALL_SCENES, watch)).toBe(false);
    expect(catalogueGap(empty, ALL_SCENES, watch)?.cause).toBe("canStillGrow");
  });

  it("reads nothing again where there is no gap to close", () =>
    expect(keepsRereading(figures(1205, 1205), ALL_SCENES, null)).toBe(false));
});

// A finished list with exclusions is short of the source's count as well.
describe("when Whisparr is said to be adding scenes", () => {
  it("says so once the count rises, until it holds for two minutes", () => {
    const rising = readsAnswering(100, 340, 340);
    const held = readsAnswering(100, 340, 340, 340, 340, 340, 340, 340, 340, 340);

    expect(catalogueGap(SHORT, ALL_SCENES, rising)?.cause).toBe("adding");
    expect(keepsRereading(SHORT, ALL_SCENES, rising)).toBe(true);
    expect(catalogueGap(SHORT, ALL_SCENES, held)?.cause).toBe("stopped");
  });

  it("says so from the moment Whisparr was asked, however long the count had held", () => {
    const asked = watchFromAsk(readsAnswering(...Array<number>(10).fill(340)), 200_000);

    expect(catalogueGap(SHORT, ALL_SCENES, asked)?.cause).toBe("adding");
    expect(catalogueGap(SHORT, ALL_SCENES, watchArrival(asked, SHORT, 320_000))?.cause).toBe(
      "stopped",
    );
  });

  it("follows the count where the source gave none, and says nothing once it holds", () => {
    const asked = watchFromAsk(null, 0);
    const uncounted = figures(340, null);

    expect(catalogueGap(uncounted, ALL_SCENES, asked)).toEqual({
      listed: 340,
      counted: null,
      cause: "adding",
    });
    expect(keepsRereading(uncounted, ALL_SCENES, asked)).toBe(true);
    const held = watchArrival(watchArrival(asked, uncounted, 15_000), uncounted, 140_000);
    expect(catalogueGap(uncounted, ALL_SCENES, held)).toBeNull();
  });

  it("does not take a list that could not be read for a list of none that then grew", () => {
    const refused = { ...figures(0, null), refusal: "whisparrCatalogueNotRead" } as const;
    const watch = watchArrival(watchArrival(null, refused, 0), SHORT, 15_000);

    expect(catalogueGap(SHORT, ALL_SCENES, watch)?.cause).toBe("canStillGrow");
  });

  it("does not take a page kept from an earlier visit for a list that then grew", () => {
    const held = readsAnswering(...Array<number>(10).fill(340));
    const returned = watchArrival(watchArrival(held, figures(80, 1205), 0), SHORT, 150_000);

    expect(catalogueGap(SHORT, ALL_SCENES, returned)?.cause).toBe("stopped");
  });
});
