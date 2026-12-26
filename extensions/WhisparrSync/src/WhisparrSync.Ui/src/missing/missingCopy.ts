/** The sentences of the Missing tab. */
import type { SceneDownload } from "../wire";
// Node, which runs the e2e specs, resolves only an explicit extension.
import {
  counted,
  DOWNLOAD_STAGE,
  groupThousands,
  NO_INSTANCE_CONNECTED,
  READ_IS_STALE,
} from "../common/ui/copy.ts";

/** The names a sentence about the list states. */
export interface ListNames {
  /** The source the page was read from. */
  readonly provider: string;
  /** The entity the list is of, such as "this studio". */
  readonly entity: string;
}

/** What the source is called before any page has answered. */
export const THE_METADATA_SOURCE = "the metadata source";

/** The name Cove's list page heads the tab's toolbar with. */
export const MISSING_TITLE = "Missing";

/** What stands in the empty search box. The search reads titles alone. */
export const MISSING_SEARCH = "Search titles…";

/** The two orderings the toolbar offers. Its own button sets the direction. */
export const SORT_BY_RELEASE_DATE = "Release date";

/** @see SORT_BY_RELEASE_DATE */
export const SORT_BY_TITLE = "Title";

/** Reads the list from the provider and the connected instance again. */
export const ACTION_REFRESH = "Refresh";

/** The step a failure of the tab ends on. */
const SELECT_REFRESH_TO_TRY_AGAIN = "Select Refresh to try again.";

/** Why Refresh is unavailable while the list is being read again. */
export const MISSING_LIST_IS_BEING_READ = "Cove is reading the list.";

/** The control that marks everything the source lists for the entity. */
export const MISSING_MONITOR_ALL = "Monitor all listed";

/** The control beside it that stops Whisparr wanting everything the list holds. */
export const MISSING_UNMONITOR_ALL = "Unmonitor all listed";

/** Why the whole-list controls are unavailable: the list they would mark is empty. */
export const MONITOR_ALL_HAS_NOTHING_TO_MARK = "This list has no scenes.";

/** Why the same controls are unavailable where the list read was refused, which also reads as size 0. */
export const MONITOR_ALL_LIST_NOT_READ = "Cove could not read this list.";

/** The selection bar's control that selects every card on the page. */
export const SELECT_SHOWN = "Select shown";

/** The control an empty list offers that puts the whole catalogue back. */
export const MISSING_CLEAR_FILTERS = "Clear filters";

/** The control it offers beside that one, which drops the title search alone. */
export const MISSING_CLEAR_SEARCH = "Clear search";

/**
 * Why the grid shows no cards, or what is wrong with the cards under the sentence, by the reason
 * the page or the reads gave.
 */
export const GRID_SENTENCE = {
  // Only for a check that did succeed.
  nothingMissing: ({ provider, entity }) => `You own every scene ${provider} has for ${entity}.`,
  nothingWhisparrListsIsMissing: ({ entity }) => `You own every scene Whisparr has for ${entity}.`,
  nothingMissingButExcluded: ({ entity }) =>
    `You own every scene Whisparr has for ${entity}, except the ones on its Import List Exclusions.`,
  sourceListsNoScenes: ({ provider, entity }) =>
    `${provider} has no scenes for ${entity}. Check the ID under "Remote IDs" in its Edit dialog.`,
  scenesNotAddedYet: ({ provider, entity }) =>
    `Whisparr has not added the scenes ${provider} has for ${entity} yet. Select Refresh later.`,
  onlyNewReleasesFollowed: ({ entity }) =>
    `Whisparr monitors only new releases for ${entity}. The older scenes are on its exclusion list. To get them, select the Whisparr button beside Edit, then select Monitor all scenes. Then remove the scenes in Whisparr's Settings → Import Lists → Import List Exclusions. Then select Refresh & Scan on the studio's page in Whisparr.`,
  noScenesMatchTheseFilters: () => "No scenes match these filters.",
  noTitlesMatch: () => "No titles match that search.",
  listNotLoaded: () => `Cove could not read this list. ${SELECT_REFRESH_TO_TRY_AGAIN}`,
  listNotPermitted: () =>
    "Your Cove account cannot read this list. It needs the Videos view permission.",
  providerUnreachable: ({ provider }) =>
    `Cove could not reach ${provider}. ${SELECT_REFRESH_TO_TRY_AGAIN}`,
  noMetadataProviderConfigured: ({ provider }) =>
    `Add ${provider} in Settings → Data Sources & Data → Metadata Servers.`,
  noProviderIdForEntity: ({ provider, entity }) =>
    `Cove has no ${provider} ID for ${entity}. Add it under "Remote IDs" in its Edit dialog.`,
  noInstanceConnected: () => NO_INSTANCE_CONNECTED,
  entityNotInWhisparr: ({ entity }) =>
    `Whisparr does not have ${entity}. Add it to see which of its scenes you do not have.`,
  whisparrCatalogueNotRead: ({ entity }) =>
    `Cove could not read the scenes Whisparr has for ${entity}. ${SELECT_REFRESH_TO_TRY_AGAIN}`,
  whisparrCatalogueTooLarge: ({ entity }) =>
    `Whisparr lists more scenes for ${entity} than Cove can read, so Cove cannot show which are missing.`,
  whisparrExclusionsNotRead: () =>
    `Cove could not read Whisparr's exclusion list. This list can include scenes you excluded. ${SELECT_REFRESH_TO_TRY_AGAIN}`,
  readIsStale: () => `${READ_IS_STALE} ${SELECT_REFRESH_TO_TRY_AGAIN}`,
} satisfies Record<string, (names: ListNames) => string>;

/** Said above the cards of an entity followed for new releases only. */
export function onlyNewReleasesListed(entity: string): string {
  return `Whisparr monitors only new releases for ${entity}. Older scenes can be absent from this list.`;
}

/** How many scenes Whisparr lists for the entity, and how many the source counts in the catalogue. */
export interface ShortList {
  readonly listed: number;
  readonly counted: number;
}

/**
 * How far Whisparr's list for an entity falls short of the metadata source's. The second figure is
 * the source's own count and not a promise about how many scenes Whisparr will end with.
 */
export function catalogueShortfall({ listed, counted: total }: ShortList, entity: string): string {
  return listed === 0
    ? `Whisparr has none of the about ${groupThousands(total)} scenes for ${entity}.`
    : `Whisparr has ${groupThousands(listed)} of about ${groupThousands(total)} scenes for ${entity}.`;
}

/** What the tab states while Whisparr can still be adding the entity's scenes. */
export function catalogueCanStillGrow(figures: ShortList, entity: string): string {
  return `${catalogueShortfall(figures, entity)} It can still be adding scenes. This list updates by itself.`;
}

/** What the tab states once Whisparr has stopped adding scenes short of the source's count. */
export function catalogueStoppedShort(figures: ShortList, entity: string): string {
  return `${catalogueShortfall(figures, entity)} It does not add scenes that are on its Import List Exclusions.`;
}

/** Heads the notice over a list Whisparr is not adding the entity's other scenes to. */
export const LIST_IS_INCOMPLETE = "This list is incomplete";

/** The same heading where the metadata source gave no count to compare the list with. */
export const LIST_CAN_BE_INCOMPLETE = "This list can be incomplete";

/** What that notice states in place of the two figures, where the source gave no count. */
export function whisparrDoesNotAddEveryScene(entity: string): string {
  return `Whisparr is not set to add every scene for ${entity}.`;
}

/** The step that notice ends on, for an account that can take it. */
export const ADD_THEM_ALL = "Add them all to see what you are missing.";

/** What the control in that notice does not do. */
export const ADDING_SCENES_DOWNLOADS_NOTHING = "This does not monitor or download anything.";

/** The control that asks Whisparr for the scenes of an entity it already has. */
export const ADD_ALL_SCENES_TO_WHISPARR = "Add all scenes to Whisparr";

/** The request did not take, said beside the control that sent it. */
export const LIST_EVERY_SCENE_DID_NOT_TAKE = "Whisparr did not add the scenes. Try again.";

/** Heads the notice while Whisparr adds the entity's scenes. */
export const WHISPARR_IS_ADDING_SCENES = "Whisparr is adding scenes";

/**
 * How far the add has got.
 *
 * @param listed how many scenes Whisparr lists for the entity
 * @param total how many the metadata source counts, or null where it gave no count
 */
export function catalogueAddProgress(listed: number, total: number | null, entity: string): string {
  const soFar =
    total === null
      ? counted(listed, "scene")
      : `${groupThousands(listed)} of about ${groupThousands(total)} scenes`;
  return `Whisparr has ${soFar} for ${entity} so far. This can take several minutes. The list updates by itself.`;
}

/** What heads the panel of ways the entity can be added. */
export const ADD_TO_WHISPARR = "Add to Whisparr";

/** The control that opens that panel. The ellipsis says nothing is sent on the press. */
export const ADD_TO_WHISPARR_CHOOSE = "Add to Whisparr…";

/** Either control while its add is in flight. */
export const ADDING_TO_WHISPARR = "Adding…";

/** The row that adds the entity for its catalogue alone, named beside the two monitor scopes. */
export const ADD_TO_WHISPARR_WITHOUT_MONITORING = "Add without monitoring";

/**
 * What that row does. Not "every scene": Whisparr adds no excluded scene, and its catalogue can stop
 * short of the source's count.
 */
export function addsWithoutMonitoring(entity: string): string {
  return `Whisparr adds ${entity} and its scenes, and Cove links the files you already have. Nothing is monitored or downloaded.`;
}

/** The instance declares no profile or no root, so no add could be composed. */
export const WHISPARR_HOLDS_NO_ADD_DEFAULTS =
  "Whisparr needs a quality profile and a root folder. Add them in Whisparr's Settings → Profiles and Whisparr's Settings → Media Management.";

/** The add was sent and did not take, said on the control that sent it. */
export function entityWasNotAdded(entity: string): string {
  return `Whisparr did not add ${entity}. Nothing was changed. Try again.`;
}

/** Whisparr took the change, and the read after it did not show the entity as monitored. */
export const ADD_TO_WHISPARR_NOT_CONFIRMED =
  "Whisparr accepted the change, but Cove could not confirm it. Reload the page.";

/** The videos of an entity that cannot be matched to a scene, for want of the source's ID. */
interface UnmatchedVideos {
  readonly count: number;
  readonly total: number;
}

// "40 of your 153 videos have no StashDB ID".
function videosWithoutAnId({ count, total }: UnmatchedVideos, provider: string): string {
  return `${groupThousands(count)} of your ${groupThousands(total)} ${total === 1 ? "video" : "videos"} ${count === 1 ? "has" : "have"} no ${provider} ID`;
}

/** Why a scene the reader has can be on the list. */
export function unmatchedVideosLine(videos: UnmatchedVideos, provider: string): string {
  return videos.count === 1
    ? `${videosWithoutAnId(videos, provider)}. Cove cannot match it, so it can show here as missing.`
    : `${videosWithoutAnId(videos, provider)}. Cove cannot match them, so some of them can show here as missing.`;
}

/** The link after that sentence, to the videos it counts. */
export function showUnmatchedVideos(count: number): string {
  return count === 1 ? "Show this video" : "Show these videos";
}

/**
 * What the same videos mean for monitoring the whole list.
 *
 * @param scenes how many scenes the list holds
 */
export function canDownloadOwnedScenes(
  scenes: number,
  videos: UnmatchedVideos,
  provider: string,
): string {
  return `This can download ${scenes === 1 ? "a scene" : "scenes"} you already have, because ${videosWithoutAnId(videos, provider)}.`;
}

/**
 * What the confirmation in front of monitoring the whole list states.
 *
 * @param count how many scenes the list holds, across every page, without the owned and excluded
 *   ones, narrowed by the search and the filters in force
 */
export function monitorAllConfirmation(count: number): string {
  return count === 1
    ? "Whisparr monitors the 1 scene in this list and downloads it when your indexers offer it."
    : `Whisparr monitors all ${groupThousands(count)} scenes in this list, across every page, and downloads each one when your indexers offer it.`;
}

/** What the confirmation in front of unmonitoring the same list states. */
export function unmonitorAllConfirmation(count: number): string {
  return count === 1
    ? "Whisparr stops monitoring the 1 scene in this list. Nothing is deleted."
    : `Whisparr stops monitoring all ${groupThousands(count)} scenes in this list, across every page. Nothing is deleted.`;
}

/** How many scenes a choice covers, or nothing where it covers one. */
function scenesCovered(n: number): string[] {
  return n === 1 ? [] : [`This covers ${String(n)} scenes.`];
}

/** What the confirmation in front of a search for the ticked scenes states. */
export function missingSearchConfirmation(count: number): string {
  return [
    ...scenesCovered(count),
    "Whisparr searches for each selected scene that it has and downloads what it finds. That uses indexer traffic and disk.",
  ].join(" ");
}

/** What the confirmation in front of monitoring the ticked scenes states. */
export function sceneMonitorConfirmation(count: number): string {
  return [
    ...scenesCovered(count),
    "Whisparr monitors each one it has and downloads it when your indexers offer it.",
  ].join(" ");
}

/** A search asked for on a scene Whisparr does not hold. A true statement, not a failure. */
export const SEARCH_WITH_NO_ENTRY = "Monitor this scene first.";

/** A scene on Whisparr's exclusion list. The tab has no control that removes one. */
export const MISSING_SCENE_IS_EXCLUDED =
  "This scene is excluded in Whisparr. Remove its exclusion there first.";

/** Where one scene is in Whisparr's queue, such as "Downloading 45%". */
export function downloadLine(download: SceneDownload): string {
  const stage = DOWNLOAD_STAGE[download.stage];
  return download.percent === null ? stage : `${stage} ${String(download.percent)}%`;
}

/** The name of the card control that ticks one scene, with the scene's title. */
export function selectSceneName(title: string): string {
  return `Select ${title}`;
}

/** The same control's name once the scene is ticked. */
export function deselectSceneName(title: string): string {
  return `Deselect ${title}`;
}

/**
 * What the card's Monitor and Unmonitor controls announce after their label, so one card's control
 * is told from the next.
 */
export function sceneInWhisparrSuffix(title: string): string {
  return `${title} in Whisparr`;
}

/** What the card's Search control announces after its label, under the same rule. */
export function searchSceneSuffix(title: string): string {
  return `for ${title}`;
}

/** The name of the card link that opens one scene where its source shows it. */
export function openSceneName(title: string, provider: string): string {
  return `Open ${title} at ${provider}`;
}

/** The name of the card link that opens one scene's page in Whisparr. */
export function openInWhisparrName(title: string): string {
  return `Open ${title} in Whisparr`;
}
