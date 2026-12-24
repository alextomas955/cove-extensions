/**
 * Missing tab answers for tests. A test passes as an override every value its assertions read, so
 * the defaults here can change without moving any assertion.
 */
import type { MissingCard, MissingFacetMenu, MissingPageView } from "../../wire";

export function missingCard(overrides: Partial<MissingCard> = {}): MissingCard {
  return {
    providerSceneId: "9d1f0e5c-0000-4000-8000-000000000001",
    title: "A scene the library does not hold",
    releaseDate: null,
    coverUrl: null,
    sceneUrl: null,
    studioName: null,
    description: null,
    performers: [],
    tags: [],
    state: "notAdded",
    ...overrides,
  };
}

export function missingPage(overrides: Partial<MissingPageView> = {}): MissingPageView {
  return {
    cards: [],
    catalogueSize: 0,
    sizeIsLowerBound: false,
    instanceCatalogueCount: 0,
    providerCatalogueCount: null,
    excludedCount: 0,
    unmatchedVideos: null,
    page: 1,
    perPage: 40,
    lastPage: 1,
    rangeFrom: 0,
    rangeTo: 0,
    refusal: "none",
    facets: [],
    sorts: [],
    sortInForce: null,
    providerName: "a source",
    ...overrides,
  };
}

// Every value the source reported.
export const YEAR: MissingFacetMenu = {
  key: "year",
  label: "Year",
  reportedValueCount: 2,
  values: [
    { value: "2024", label: "2024" },
    { value: "2023", label: "2023" },
  ],
};

// Part of what the source reported, because the source serves one page.
export const PERFORMER: MissingFacetMenu = {
  key: "performer",
  label: "Performer",
  reportedValueCount: 400,
  values: [
    { value: "p-1", label: "Ada Byron" },
    { value: "p-2", label: "Grace Hopper" },
  ],
};
