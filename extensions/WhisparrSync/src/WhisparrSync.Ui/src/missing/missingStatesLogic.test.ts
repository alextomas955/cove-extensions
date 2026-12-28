import { expect, it } from "vitest";

import { missingCard, missingPage } from "../common/lib/testAnswers";
import type { MissingPageView } from "../wire";
import type { ArrivalWatch } from "./catalogueGapLogic";
import { gridAnswer, type GridAnswer, type GridSituation } from "./missingStatesLogic";

const WITH_A_CARD: Partial<MissingPageView> = { cards: [missingCard()], catalogueSize: 1 };

const FAILED = { reading: false, failed: true };

const NEW_RELEASES: Partial<GridSituation> = {
  entity: { kind: "studio", scope: "futureScenes", readsCatalogue: true },
};

function figures(listed: number, counted: number | null): Partial<MissingPageView> {
  return { instanceCatalogueCount: listed, providerCatalogueCount: counted };
}

function arrival(over: Partial<ArrivalWatch>): Partial<GridSituation> {
  return {
    arrival: { listed: 0, listedSince: 0, asOf: 0, settled: false, adding: false, ...over },
  };
}

it.each<[string, Partial<MissingPageView> | null, Partial<GridSituation>, GridAnswer]>([
  ["a page of cards", WITH_A_CARD, {}, null],
  [
    "a first read in flight",
    null,
    { read: { reading: true, failed: false, hasContent: false } },
    null,
  ],
  // Every reason for an empty list would contradict the size that the page states.
  ["a page past the end of the list", { catalogueSize: 665 }, {}, null],
  // Cove's own route failed, so the source was never asked and is not blamed.
  [
    "a first read that failed",
    null,
    { read: { ...FAILED, hasContent: false } },
    { kind: "listNotLoaded" },
  ],
  [
    "a later read that failed",
    WITH_A_CARD,
    { read: { ...FAILED, hasContent: true } },
    { kind: "readIsStale" },
  ],
  [
    "a read Cove refused the account, over a page that landed before it",
    WITH_A_CARD,
    { read: { ...FAILED, hasContent: true }, readRefused: true },
    { kind: "listNotPermitted" },
  ],
  [
    "a source that did not answer",
    { refusal: "providerUnreachable" },
    {},
    { kind: "providerUnreachable" },
  ],
  [
    "excluded scenes that were not read",
    { refusal: "whisparrExcludedScenesNotRead" },
    { filtersActive: true },
    { kind: "whisparrExcludedScenesNotRead" },
  ],
  [
    "a first read that failed while Whisparr is down",
    null,
    { read: { ...FAILED, hasContent: false }, whisparrIsDown: true },
    { kind: "whisparrNotReached" },
  ],
  [
    "a list Whisparr did not answer while it is down",
    { refusal: "whisparrCatalogueNotRead" },
    { whisparrIsDown: true },
    { kind: "whisparrNotReached" },
  ],
  // The notice above the list says that Whisparr is down.
  [
    "an older list on screen while Whisparr is down",
    { ...WITH_A_CARD, refusal: "whisparrExclusionsNotRead" },
    { whisparrIsDown: true },
    null,
  ],
  [
    "an older list on screen after a failed read, while Whisparr is down",
    WITH_A_CARD,
    { read: { ...FAILED, hasContent: true }, whisparrIsDown: true },
    null,
  ],
  [
    "a source that did not answer while Whisparr is down",
    { refusal: "providerUnreachable" },
    { whisparrIsDown: true },
    { kind: "providerUnreachable" },
  ],
  [
    "exclusions that were not read, with cards to warn about",
    { ...WITH_A_CARD, refusal: "whisparrExclusionsNotRead" },
    {},
    { kind: "whisparrExclusionsNotRead" },
  ],
  [
    "exclusions that were not read, with no card",
    { refusal: "whisparrExclusionsNotRead" },
    {},
    { kind: "nothingWhisparrListsIsMissing" },
  ],
  [
    "filters and a search that match nothing",
    figures(0, 3806),
    { filtersActive: true, searchActive: true },
    { kind: "noScenesMatchTheseFilters" },
  ],
  ["a search that matches nothing", {}, { searchActive: true }, { kind: "noTitlesMatch" }],
  ["a source that counts no scene", figures(0, 0), NEW_RELEASES, { kind: "sourceListsNoScenes" }],
  [
    "a studio monitored for new releases only",
    figures(0, 3806),
    NEW_RELEASES,
    { kind: "onlyNewReleasesFollowed" },
  ],
  [
    "a performer monitored for new releases only, with every older scene owned",
    figures(12, 12),
    { entity: { kind: "performer", scope: "futureScenes", readsCatalogue: true } },
    { kind: "nothingMissing" },
  ],
  [
    "a studio whose scenes Whisparr was not asked for",
    figures(2, 154),
    { entity: { kind: "studio", scope: null, readsCatalogue: false } },
    { kind: "statedByTheNotice" },
  ],
  [
    "scenes Whisparr is adding",
    figures(2, 154),
    arrival({ listed: 2, adding: true }),
    { kind: "statedByTheNotice" },
  ],
  // Filters, the way back to an excluded scene, stands only where there is a list.
  [
    "a studio whose scenes Whisparr was not asked for, with every listed scene excluded",
    { ...figures(2, 154), excludedCount: 2 },
    { entity: { kind: "studio", scope: null, readsCatalogue: false } },
    { kind: "nothingMissingButExcluded" },
  ],
  [
    "a count that can still grow",
    figures(0, 3806),
    {},
    { kind: "scenesCanStillArrive", listed: 0, counted: 3806 },
  ],
  [
    "a count that stopped at zero",
    figures(0, 3806),
    arrival({ settled: true }),
    { kind: "scenesNotAddedYet" },
  ],
  [
    "a count that stopped short",
    figures(40, 41),
    arrival({ listed: 40, settled: true }),
    { kind: "nothingWhisparrListsIsMissing" },
  ],
  ["a source that gave no count", figures(12, null), {}, { kind: "nothingWhisparrListsIsMissing" }],
  [
    "scenes taken out by Whisparr's exclusions",
    { ...figures(12, 12), excludedCount: 2 },
    {},
    { kind: "nothingMissingButExcluded" },
  ],
  ["every scene owned", figures(12, 12), {}, { kind: "nothingMissing" }],
])("%s", (_, page, over, answer) =>
  expect(
    gridAnswer({
      read: { reading: false, failed: false, hasContent: true },
      readRefused: false,
      whisparrIsDown: false,
      view: page === null ? null : missingPage(page),
      filtersActive: false,
      searchActive: false,
      entity: { kind: "studio", scope: "allScenes", readsCatalogue: true },
      arrival: null,
      ...over,
    }),
  ).toEqual(answer),
);
