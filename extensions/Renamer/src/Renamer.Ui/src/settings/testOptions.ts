/** Test input and not the defaults, which the C# record owns. */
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
    routeByStudio: null,
    routeByTag: null,
    routeByPath: null,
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

export function optionsView(overrides: Partial<OptionsView> = {}): OptionsView {
  return {
    options: someOptions(),
    pendingNameMigration: false,
    pendingDestinationMigration: false,
    unreadable: false,
    ...overrides,
  };
}

/** A save replaces the whole stored document. */
export function serveOptions(view: OptionsView = optionsView()): void {
  let stored = view;
  onRoute("GET", "options", () => stored);
  onRoute("PUT", "options", ({ body }) => {
    stored = { ...stored, options: body as RenamerOptions, unreadable: false };
    return stored;
  });
}
