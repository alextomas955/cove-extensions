/**
 * A complete options object, for a test that has to pass one and does not care what it holds.
 *
 * The values are test input, not the product's defaults. The defaults live in the C# record and reach
 * the panel from the options endpoint, so a panel-side copy of them would be a second declaration free
 * to drift. A test that depends on a particular value sets that one and leaves the rest.
 */
import { onRoute } from "../common/lib/testHost";
import type { OptionsView, RenamerOptions } from "./options";

export function someOptions(): RenamerOptions {
  return {
    filenameTemplate: "{$date - }$title",
    folderTemplate: "",
    folderRoot: "",
    dateFormat: "yyyy-MM-dd",
    durationFormat: String.raw`hh\-mm\-ss`,
    performers: {
      separator: " ",
      maxCount: 0,
      onOverflow: "dropAll",
      sort: "nameAsc",
      whitelistIds: [],
      blacklistIds: [],
      ignoreGenders: [],
      genderOrder: [],
    },
    tags: {
      separator: " ",
      maxCount: 0,
      onOverflow: "dropAll",
      sort: "nameAsc",
      whitelistIds: [],
      blacklistIds: [],
      ignoreGenders: [],
      genderOrder: [],
    },
    illegalReplacement: "",
    spaceReplacement: "",
    removeCharacters: "",
    case: "none",
    asciiTransliterate: false,
    normalizePunctuation: true,
    filenameMax: 255,
    fullPathMax: 259,
    crossVolumeConcurrency: 2,
    sameVolumeConcurrency: 8,
    freeSpaceHeadroomBytes: 1073741824,
    dropOrder: [],
    onlyOrganized: false,
    filenameAsTitle: true,
    requiredFields: [],
    duplicateSuffixFormat: " ({n})",
    autoRenamerOnUpdate: false,
    studioDestinations: {},
    tagDestinations: {},
    pathDestinations: [],
    excludeTagIds: [],
    excludeStudioIds: [],
    excludePaths: [],
    associatedExtensions: [],
    unorganizedDestination: null,
    removeEmptyFolder: false,
    squeezeStudioNames: false,
    fieldReplacers: [],
    stripLeadingArticles: false,
    articles: [],
    preventTitlePerformer: false,
    preventConsecutiveSegments: true,
    kinds: {},
  };
}

/** The settings endpoint's answer over {@link someOptions}, with nothing outstanding. */
export function optionsView(overrides: Partial<OptionsView> = {}): OptionsView {
  return {
    options: someOptions(),
    pendingNameMigration: false,
    pendingDestinationMigration: false,
    unreadable: false,
    ...overrides,
  };
}

/** Answers the settings routes from `view`. A save replaces the whole stored document. */
export function serveOptions(view: OptionsView = optionsView()): void {
  let stored = view;
  onRoute("GET", "options", () => stored);
  onRoute("PUT", "options", ({ body }) => {
    stored = { ...stored, options: body as RenamerOptions, unreadable: false };
    return stored;
  });
}
