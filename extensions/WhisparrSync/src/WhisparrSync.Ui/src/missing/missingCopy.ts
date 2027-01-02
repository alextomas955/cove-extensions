import type { MissingBulkVerb, SceneDownload, WhisparrEntityKind } from "../wire";
import type { StoppableVerb } from "./cardContent";
// The e2e specs load this module under Node, which resolves only an explicit extension.
import {
  COULD_NOT_REACH_WHISPARR,
  counted,
  DOWNLOAD_STAGE,
  groupThousands,
  NO_INSTANCE_CONNECTED,
  sceneExcludeConfirmation,
  severalIdsFrom,
  underRemoteIds,
  VERB_LABEL,
} from "../common/ui/copy.ts";

export interface ListNames {
  readonly provider: string;
  readonly kind: WhisparrEntityKind;
  /** Such as "this studio". */
  readonly entity: string;
}

export const MISSING_TITLE = "Missing";

export const MISSING_SEARCH = "Search titles…";

export const SORT_BY_RELEASE_DATE = "Release date";

export const SORT_BY_TITLE = "Title";

export const ACTION_REFRESH = "Refresh";

const SELECT_REFRESH_TO_TRY_AGAIN = "Select Refresh to try again.";

export const MISSING_LIST_IS_BEING_READ = "Loading the list.";

export const MISSING_MONITOR_ALL = "Monitor all listed";

export const MISSING_UNMONITOR_ALL = "Unmonitor all listed";

export const MONITOR_ALL_HAS_NOTHING_TO_MARK = "This list has no scenes.";

/** A refused read also reads as an empty list. */
export const MONITOR_ALL_LIST_NOT_READ = "Cove could not read this list.";

export const SELECT_SHOWN = "Select shown";

export const STUDIO_SEARCH = "Search studios";

export const STUDIO_LIST = "Studios";

/** @param matching - null while nothing is typed */
export function studiosShown(matching: number | null, all: number): string {
  const total = counted(all, "studio");
  return matching === null ? total : `${groupThousands(matching)} of ${total}`;
}

export const NO_STUDIOS_MATCH = "No studios match that search.";

export const MISSING_CLEAR_FILTERS = "Clear filters";

export const MISSING_CLEAR_SEARCH = "Clear search";

const EXCLUDED_FILTER = "Filters → Status → Excluded";

/** For a list that was read before Whisparr stopped. */
export const WHISPARR_NOT_REACHED_OLDER_LIST =
  "Cove could not reach Whisparr, so this list may be out of date. Check that Whisparr is running, then select Refresh.";

export const GRID_SENTENCE = {
  // Only for a check that did succeed.
  nothingMissing: ({ provider, entity }) => `You have every scene ${provider} has for ${entity}.`,
  nothingWhisparrListsIsMissing: ({ entity }) => `You have every scene Whisparr has for ${entity}.`,
  nothingMissingButExcluded: ({ entity }) =>
    `You have every scene Whisparr has for ${entity}, except the excluded ones. To see those, select ${EXCLUDED_FILTER}.`,
  sourceListsNoScenes: ({ provider, kind, entity }) =>
    `${provider} has no scenes for ${entity}. Check the ID ${underRemoteIds(kind)}.`,
  scenesNotAddedYet: ({ provider, entity }) =>
    `Whisparr has not added the scenes ${provider} has for ${entity} yet. Select Refresh later.`,
  noScenesMatchTheseFilters: () => "No scenes match these filters.",
  noTitlesMatch: () => "No titles match that search.",
  listNotLoaded: () => `Cove could not read this list. ${SELECT_REFRESH_TO_TRY_AGAIN}`,
  listNotPermitted: () => "You need the Videos view permission to see this list.",
  providerUnreachable: ({ provider }) =>
    `Cove could not reach ${provider}. ${SELECT_REFRESH_TO_TRY_AGAIN}`,
  providerRefusedKey: ({ provider }) =>
    `${provider} refused Cove's API key. Check it in Settings → Data Sources & Data → Metadata Servers.`,
  noMetadataProviderConfigured: ({ provider }) =>
    `To see this list, add ${provider} with its API key in Settings → Data Sources & Data → Metadata Servers.`,
  noProviderIdForEntity: ({ provider, kind }) =>
    `This ${kind} has no ${provider} ID. Add it ${underRemoteIds(kind)}.`,
  severalProviderIdsForEntity: ({ provider, kind }) => severalIdsFrom(kind, provider),
  noInstanceConnected: () => NO_INSTANCE_CONNECTED,
  entityNotInWhisparr: ({ entity }) =>
    `Whisparr does not have ${entity}. Add it to see which scenes you are missing.`,
  whisparrNotReached: () => `${COULD_NOT_REACH_WHISPARR} ${SELECT_REFRESH_TO_TRY_AGAIN}`,
  whisparrCatalogueNotRead: ({ entity }) =>
    `Cove could not read the scenes Whisparr has for ${entity}. ${SELECT_REFRESH_TO_TRY_AGAIN}`,
  whisparrCatalogueTooLarge: ({ entity }) =>
    `Whisparr lists more scenes for ${entity} than Cove can read, so Cove cannot show which are missing.`,
  whisparrExclusionsNotRead: () =>
    `Cove could not read Whisparr's exclusion list, so excluded scenes may show here. ${SELECT_REFRESH_TO_TRY_AGAIN}`,
  whisparrExcludedScenesNotRead: () =>
    `Cove could not read Whisparr's exclusion list, so it cannot show the excluded scenes. ${SELECT_REFRESH_TO_TRY_AGAIN}`,
  readIsStale: () =>
    `Cove could not refresh this list, so it may be out of date. ${SELECT_REFRESH_TO_TRY_AGAIN}`,
} satisfies Record<string, (names: ListNames) => string>;

/** Whisparr lists a studio's own scenes and never its sub-studios'. */
export const THIS_STUDIO_ONLY =
  "This list covers this studio only. Each sub-studio has its own Missing tab.";

export interface ShortList {
  readonly listed: number;
  readonly counted: number;
}

/**
 * The second figure is the source's own count, and not a promise of how many Whisparr will end
 * with.
 */
export function catalogueShortfall({ listed, counted: total }: ShortList, entity: string): string {
  return `Whisparr has ${groupThousands(listed)} of about ${groupThousands(total)} scenes for ${entity}.`;
}

export function catalogueCanStillGrow(figures: ShortList, entity: string): string {
  return `${catalogueShortfall(figures, entity)} It may still be adding scenes. This list updates by itself.`;
}

export function catalogueStoppedShort(figures: ShortList, entity: string): string {
  return `${catalogueShortfall(figures, entity)} It does not add scenes that are on its exclusion list.`;
}

export const LIST_IS_INCOMPLETE = "This list is incomplete";

/** For a source that gave no count. */
export const LIST_CAN_BE_INCOMPLETE = "This list may be incomplete";

/** For a source that gave no count. */
export function whisparrDoesNotAddEveryScene(entity: string): string {
  return `Whisparr is not set to add every scene for ${entity}.`;
}

export const ADDING_SCENES_DOWNLOADS_NOTHING =
  "Adding scenes does not monitor or download anything.";

export const ADD_ALL_SCENES_TO_WHISPARR = "Add all scenes to Whisparr";

export const WHISPARR_IS_ADDING_SCENES = "Whisparr is adding scenes";

/** @param total null where the source gave no count */
export function catalogueAddProgress(listed: number, total: number | null, entity: string): string {
  const soFar =
    total === null
      ? counted(listed, "scene")
      : `${groupThousands(listed)} of about ${groupThousands(total)} scenes`;
  return `Whisparr has ${soFar} for ${entity} so far. This can take several minutes. The list updates by itself.`;
}

export const ADD_TO_WHISPARR = "Add to Whisparr";

/** The ellipsis says that nothing is sent on the press. */
export const ADD_TO_WHISPARR_CHOOSE = "Add to Whisparr…";

export const ADDING_TO_WHISPARR = "Adding…";

export const ADD_TO_WHISPARR_WITHOUT_MONITORING = "Add without monitoring";

/**
 * Not "every scene": Whisparr adds no excluded scene, and its catalogue can stop short of the
 * source's count.
 */
export function addsWithoutMonitoring(entity: string): string {
  return `Adds ${entity} and its scenes to Whisparr and links your files. Nothing is monitored or downloaded.`;
}

/** Videos that cannot be matched to a scene, for want of the source's ID. */
interface UnmatchedVideos {
  readonly count: number;
  readonly total: number;
}

// "40 of your 153 videos have no StashDB ID", as part of a sentence.
function videosWithoutAnId({ count, total }: UnmatchedVideos, provider: string): string {
  if (count === total) {
    return total === 1
      ? `your video has no ${provider} ID`
      : `none of your ${groupThousands(total)} videos has a ${provider} ID`;
  }
  return `${groupThousands(count)} of your ${groupThousands(total)} videos ${count === 1 ? "has" : "have"} no ${provider} ID`;
}

export function unmatchedVideosLine(videos: UnmatchedVideos, provider: string): string {
  const without = videosWithoutAnId(videos, provider);
  const stated = without.charAt(0).toUpperCase() + without.slice(1);
  const show = showUnmatchedVideos(videos.count);
  return videos.count === 1
    ? `${stated}, so it may show here as missing. To add the ID, ${show}, select it, then select Research.`
    : `${stated}, so some of them may show here as missing. To add the IDs, ${show}, select them, then select Research.`;
}

/** The words of `unmatchedVideosLine` that lead to the videos. */
export function showUnmatchedVideos(count: number): string {
  return count === 1 ? "show this video" : "show these videos";
}

export function anyway(verb: StoppableVerb): string {
  return `${VERB_LABEL[verb]} anyway`;
}

export function canDownloadOwnedScenes(
  scenes: number,
  videos: UnmatchedVideos,
  provider: string,
): string {
  return `This can download ${scenes === 1 ? "a scene" : "scenes"} you already have, because ${videosWithoutAnId(videos, provider)}.`;
}

/** The heading of a question about scenes, such as "Monitor 3 scenes". */
export function scenesQuestionTitle(verb: MissingBulkVerb, count: number): string {
  return `${VERB_LABEL[verb]} ${counted(count, "scene")}`;
}

const COVERS_EVERY_PAGE = "This covers every page of the list.";

/**
 * @param count the whole list under the search and the filters, without owned and excluded scenes
 */
export function monitorAllConfirmation(count: number): string {
  return count === 1
    ? sceneMonitorConfirmation(count)
    : `${COVERS_EVERY_PAGE} ${sceneMonitorConfirmation(count)}`;
}

export function unmonitorAllConfirmation(count: number): string {
  return count === 1 ? "Nothing is deleted." : `${COVERS_EVERY_PAGE} Nothing is deleted.`;
}

export function missingSearchConfirmation(count: number): string {
  return count === 1
    ? "If this scene is in Whisparr, Whisparr searches for it and downloads what it finds."
    : "Only scenes already in Whisparr are searched. Whisparr downloads what it finds.";
}

export function sceneMonitorConfirmation(count: number): string {
  return `Whisparr downloads ${count === 1 ? "it" : "each scene"} when your indexers have it.`;
}

export const NOT_RELEASED_YET = "Not released yet";

export const SEARCH_WITH_NO_ENTRY = "Monitor this scene first.";

export function missingExcludeConfirmation(count: number): string {
  const [they, leave, come, them] =
    count === 1 ? ["It", "leaves", "comes", "it"] : ["They", "leave", "come", "them"];
  return `${sceneExcludeConfirmation(count)}\n\n${they} ${leave} this list. To bring ${them} back, select ${EXCLUDED_FILTER}, then ${VERB_LABEL.removeExclusion}. ${they} ${come} back unmonitored, unless a monitored studio or performer adds ${them}.`;
}

export const MISSING_SCENE_IS_EXCLUDED = `This scene is excluded. To remove the exclusion, select ${EXCLUDED_FILTER}.`;

export function sceneWasExcluded(title: string): string {
  return `${title} is excluded. To bring it back, select ${EXCLUDED_FILTER}, then ${VERB_LABEL.removeExclusion}.`;
}

/** @param stillMonitored a scene that was excluded in Whisparr itself can still be monitored there */
export function exclusionWasRemoved(title: string, stillMonitored = false): string {
  return stillMonitored
    ? `${title} is no longer excluded. Whisparr monitors it and can download it.`
    : `${title} is no longer excluded, but that does not monitor it.`;
}

/** Such as "Downloading 45%". */
export function downloadLine(download: SceneDownload): string {
  const stage = DOWNLOAD_STAGE[download.stage];
  return download.percent === null ? stage : `${stage} ${String(download.percent)}%`;
}

/** Such as "2 downloads", in place of the stage of one. */
export function downloadsLine(count: number): string {
  return counted(count, "download");
}

export function selectSceneName(title: string): string {
  return `Select ${title}`;
}

export function deselectSceneName(title: string): string {
  return `Deselect ${title}`;
}

/** Announced after a control's label, so one card's control is told from the next. */
export function sceneInWhisparrSuffix(title: string): string {
  return `${title} in Whisparr`;
}

export function exclusionOfSceneSuffix(title: string): string {
  return `of ${title} in Whisparr`;
}

export function searchSceneSuffix(title: string): string {
  return `for ${title}`;
}

/** Announced after the name of the link. */
export const THE_DOWNLOADS = "the downloads that need a decision";

export function inAllOfWhisparr(count: number): string {
  return `${counted(count, "download")} in all of Whisparr ${count === 1 ? "needs" : "need"} a decision.`;
}

export const REVIEW_DOWNLOAD = "Review download";

export function reviewDownloadSuffix(title: string): string {
  return `for ${title}`;
}

export function openInWhisparrName(title: string): string {
  return `Open ${title} in Whisparr`;
}
