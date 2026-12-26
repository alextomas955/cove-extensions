/** The product's specified sentences. */
import type {
  LibraryCardKind,
  MetadataSource,
  MonitorScope,
  SceneBatchVerb,
  SceneDownload,
  SceneDownloadStage,
  SetupCheckKind,
  SetupFailureReason,
  WhisparrEntityKind,
} from "../../wire";

/** The library toolbar control's own name while the card badges are hidden. */
export const SHOW_WHISPARR_STATUS = "Show Whisparr status";

/** The same control's name once the badges are on. */
export const HIDE_WHISPARR_STATUS = "Hide Whisparr status";

/** What the row's counts are over, stated before them. */
export const ON_THIS_PAGE = "On this page";

/** The same, on a page so long that Cove draws only the cards near the reader. */
export const ON_SCREEN = "On screen";

/** The row while its cards are still being read, with or without the counts so far beside it. */
export const CHECKING_WHISPARR = "Checking Whisparr";

/** The badges are on where the display mode draws none, said on the control that turned them on. */
export const NO_PLACE_FOR_A_CARD_STATUS_HERE = "Select Grid to see Whisparr status on the cards.";

/** The same on a group's items, which can all be images or galleries with Grid already selected. */
export const NO_PLACE_FOR_A_GROUP_ITEM_STATUS_HERE =
  "Whisparr status shows only on video cards in Grid.";

/**
 * Each scene verb's label on the surfaces that offer it and in its job title. The scene tab's add
 * is the exception and reads {@link SCENE_ADD}.
 */
export const VERB_LABEL: Record<SceneBatchVerb, string> = {
  add: "Add",
  monitor: "Monitor",
  unmonitor: "Unmonitor",
  search: "Search",
  exclude: "Exclude",
  removeExclusion: "Remove exclusion",
};

/** What unmonitoring a studio or performer leaves in place, stated where it is chosen. */
export const UNMONITOR_KEEPS_MONITORED_SCENES = "Scenes already monitored can still download.";

/**
 * The five names an entity's Whisparr state goes by, wherever one appears.
 *
 * Reusing one for a different meaning in another view changes what the product means by a state.
 */
export const STATE_MONITORED = "Monitored";

/** @see STATE_MONITORED */
export const STATE_UNMONITORED = "Unmonitored";

/** @see STATE_MONITORED */
export const STATE_NOT_ADDED = "Not added";

/** @see STATE_MONITORED */
export const STATE_EXCLUDED = "Excluded";

/** @see STATE_MONITORED */
export const STATE_STATUS_UNKNOWN = "Unknown";

/** The entity control's own name before its monitored state has been read. */
export const WHISPARR_UNREAD = "Whisparr";

/** The entity control's own name while Whisparr does not have the entity. */
export const WHISPARR_NOT_MONITORED = `Whisparr: ${STATE_NOT_ADDED}`;

/** The same control's name while Whisparr has the entity and does not monitor it. */
export const WHISPARR_IN_WHISPARR_NOT_MONITORED = `Whisparr: ${STATE_UNMONITORED}`;

/** The same control's name once the connected instance monitors the entity. */
export const WHISPARR_MONITORED = `Whisparr: ${STATE_MONITORED}`;

/** The same control's name when the read answered a refusal, which states no monitored state. */
export const WHISPARR_STATUS_UNKNOWN = `Whisparr: ${STATE_STATUS_UNKNOWN}`;

/** The same control's name while no Whisparr is connected. */
export const WHISPARR_NOT_CONNECTED = "Whisparr: Not connected";

/** The same control's name when Cove holds no usable ID for the entity, so Whisparr was never asked. */
export const WHISPARR_NO_USABLE_ID = "Whisparr: No usable ID";

/** The label on the row that names a studio's scope, for an account that cannot change it. */
export const MONITOR_SCOPE_FACT = "Scope";

/** Each monitor scope as that row names it. */
export const MONITOR_SCOPE_VALUE: Record<MonitorScope, string> = {
  futureScenes: "New releases",
  allScenes: "All scenes",
};

/** Each monitor scope as it reads after "Monitored". */
const SCOPE_NAME: Record<MonitorScope, string> = {
  futureScenes: "new releases",
  allScenes: "all scenes",
};

/** The entity control's name once Whisparr monitors the entity, with the scope it monitors at. */
export function whisparrMonitoredName(scope: MonitorScope): string {
  return `${WHISPARR_MONITORED}, ${SCOPE_NAME[scope]}`;
}

/** The result line after a monitor scope was changed directly, with no job. */
export function monitoredScopeResult(scope: MonitorScope): string {
  return `${STATE_MONITORED}: ${SCOPE_NAME[scope]}.`;
}

/** The result line after an entity was unmonitored. */
export function stoppedMonitoringResult(noun: WhisparrEntityKind): string {
  return `Whisparr stopped monitoring this ${noun}.`;
}

/** A scope change on an entity Whisparr stopped monitoring after the menu read it. */
export function scopeNeedsMonitoring(noun: WhisparrEntityKind): string {
  return `Whisparr does not monitor this ${noun} now. Select the row again to monitor it.`;
}

/** The result line after Whisparr took a search for everything it monitors for one entity. */
export const SEARCHING_FOR_MONITORED_SCENES = "Whisparr is searching for the monitored scenes.";

/**
 * The entity's Whisparr status could not be read, said beside a control that reads it again.
 *
 * @param noun what the entity is, in the singular: scene, studio or performer
 */
export function statusNotRead(noun: string): string {
  return `Cove could not read this ${noun} from Whisparr.`;
}

/**
 * The status read was refused because the account lacks `videos.read`, which reading again needs
 * too.
 */
export const STATUS_NEEDS_VIDEOS_VIEW =
  "Your Cove account cannot read Whisparr status. It needs the Videos view permission.";

/** The library page's status request failed, said where the count row reads it again. */
export const STATUS_COULD_NOT_BE_READ = "Cove could not read the Whisparr status.";

/** An action that did not finish. The failure can be in Cove's own route, so Whisparr is not named. */
export const ACTION_DID_NOT_REACH_WHISPARR =
  "Cove could not finish the change. Nothing was changed. Try again.";

/** The same on a studio, performer or scene page, where Whisparr can still have made the change. */
export const CHANGE_DID_NOT_FINISH = "Cove could not finish the change. Try again.";

/** An action on a studio or performer page that Whisparr declined. */
export const CHANGE_WAS_REFUSED =
  "Whisparr refused the change. The reason is in Whisparr's System → Log Files.";

/** Why a control whose job waits for other jobs cannot be pressed. */
export const JOB_WAITS_FOR_OTHERS = "The job waits for other jobs.";

/** A background job the last action started, while Cove runs other jobs first. */
export const RUN_IS_WAITING = `${JOB_WAITS_FOR_OTHERS} Its result will be in Settings → Operations → Jobs.`;

/** The same job, once it runs. */
export const RUN_IS_RUNNING =
  "The job is running. Its result will be in Settings → Operations → Jobs.";

/** A job that completed and reported no result line of its own. */
export const RUN_FINISHED = "The job finished. The result is in Settings → Operations → Jobs.";

/** A job that failed and reported no reason of its own. */
export const RUN_DID_NOT_FINISH =
  "The job stopped before it finished. The reason is in Settings → Operations → Jobs.";

/** A job that was cancelled before it reported anything. */
export const RUN_WAS_CANCELLED = "The job was cancelled.";

/** A job whose status Cove no longer answers for. It can still run. */
export const RUN_RESULT_NOT_READ =
  "Cove could not read the job's result. Check Settings → Operations → Jobs.";

/** The monitor verb at the narrower scope. */
export const SCOPE_FUTURE_SCENES = "Monitor new releases";

/** What the narrower scope does to the older scenes, stated where the scope is chosen. */
export const NEW_RELEASES_ONLY_EXCLUDES_OLDER_SCENES =
  "New scenes can download. Older scenes go on Whisparr's exclusion list.";

/** The monitor verb at the wider scope, named for what it does with what Whisparr already lists. */
export const SCOPE_ALL_SCENES = "Monitor all scenes";

/** A refusal of the whole gesture that is not for the setup. */
export const RUN_WAS_NOT_STARTED = "Cove could not start the job. Try again.";

/** The overlay's way out when there is nothing to choose between. */
export const BULK_CLOSE = "Close";

/** The three secondary actions, named as the product names them everywhere it offers them. */
/** Re-checks the catalogue against the provider and the connected instance. */
export const ACTION_REFRESH = "Refresh";

export const ACTION_ADD_ALL_MISSING = "Add my scenes";
export const ACTION_REFLECT_OWNED = "Link my files";
export const ACTION_SEARCH_ALL_MONITORED = "Search all monitored";

/** What Add my scenes does, stated on its row. */
export const ADD_MY_SCENES_DETAIL =
  "Adds and links your scenes that Whisparr does not have. Nothing is downloaded.";

/** What Link my files does, stated on its row. */
export const LINK_MY_FILES_DETAIL =
  "Tells Whisparr which of its scenes you have. Nothing is downloaded.";

/** What a Search all monitored row does, on every surface that offers it. */
export const SEARCH_ALL_MONITORED_DETAIL = "Whisparr searches now and downloads what it finds.";

/** What each row over a video selection does. */
export const SCENE_BATCH_DETAIL: Record<SceneBatchVerb, string> = {
  add: "Nothing is monitored or downloaded.",
  monitor: "Only scenes in Whisparr. They can download.",
  unmonitor: "Stops automatic downloads. Nothing is deleted.",
  search: "Only monitored scenes. Whisparr downloads what it finds.",
  exclude: "Whisparr stops monitoring them and does not add them again.",
  removeExclusion: "Whisparr can add them again.",
};

/** Why the Search row is unavailable over a video selection larger than one search may hold. */
export function searchLimitReason(max: number): string {
  return `Select ${groupThousands(max)} or fewer scenes to search.`;
}

/** What the panel states over a selection larger than any row may act on. */
export function tooManySelected(kind: LibraryCardKind, max: number) {
  return {
    title: `Too many ${nounOfCard(kind)}s selected`,
    body: `Select ${groupThousands(max)} or fewer.`,
  };
}

/** Why a control is unavailable while the last thing asked for is still on its way. */
export const WAITING_FOR_WHISPARR = "Cove is waiting for Whisparr.";

/** Where the settings page sits in Cove's menus. A sentence outside that page draws it as a link. */
export const SETTINGS_PATH = "Settings → Extensions → Whisparr Sync";

/** Where Cove serves that page: `/settings/` plus the tab key the manifest declares. */
export const SETTINGS_HREF = "/settings/whisparr-sync";

/** Nothing is connected, said on a page that is not the settings page. */
export const NO_INSTANCE_CONNECTED = `Whisparr is not connected. Connect it in ${SETTINGS_PATH}.`;

/**
 * The account that asked holds no read over the entity, said where a read was refused.
 *
 * @param noun what the entity is, in the singular: scene, studio or performer
 */
export function callerMayNotRead(noun: string): string {
  return `Your Cove account does not have access to this ${noun}.`;
}

/**
 * The same refusal, said where an action was refused.
 *
 * @param noun what the entity is, in the singular: scene, studio or performer
 */
export function callerMayNotReach(noun: string): string {
  return `${callerMayNotRead(noun)} Nothing was changed.`;
}

/**
 * Where Cove edits an entity's Remote IDs.
 *
 * @param noun what the entity is, in the singular: scene, studio, performer or tag
 */
function editPlaceOf(noun: "scene" | WhisparrEntityKind): string {
  return noun === "scene" ? "the video's Edit tab" : `the ${noun}'s Edit dialog`;
}

// A tab takes "on", a dialog takes "in".
function underRemoteIds(noun: "scene" | WhisparrEntityKind): string {
  return `under "Remote IDs" ${noun === "scene" ? "on" : "in"} ${editPlaceOf(noun)}`;
}

/** Each metadata source as a reader knows it. */
export const SOURCE_NAME: Record<MetadataSource, string> = {
  stashDb: "StashDB",
  thePornDb: "ThePornDB",
};

// Cove keeps the IDs of a scene on its video.
const holderOf = (noun: "scene" | WhisparrEntityKind) => (noun === "scene" ? "video" : noun);

/**
 * The entity has no ID from the metadata source the connected instance identifies entities by.
 *
 * @param noun what the entity is, in the singular: scene, studio or performer
 * @param source the instance's source, or null where the answer named none
 */
export function noLinkFromTheInstanceSource(
  noun: "scene" | WhisparrEntityKind,
  source: MetadataSource | null,
): string {
  if (source === null) {
    return `This ${holderOf(noun)} has no ID from the metadata source Whisparr uses. Add it ${underRemoteIds(noun)}.`;
  }
  const name = SOURCE_NAME[source];
  return `This ${holderOf(noun)} has no ${name} ID. Whisparr finds ${noun}s only by ${name} ID. Add it ${underRemoteIds(noun)}.`;
}

/**
 * The entity carries several IDs the connected instance would read as the same source, naming
 * different entities.
 *
 * @param noun what the entity is, in the singular: scene, studio or performer
 * @param source the instance's source, or null where the answer named none
 */
export function severalLinksFromTheInstanceSource(
  noun: "scene" | WhisparrEntityKind,
  source: MetadataSource | null,
): string {
  const links =
    source === null
      ? "IDs from the metadata source Whisparr uses that disagree"
      : `more than one ${SOURCE_NAME[source]} ID`;
  return `This ${holderOf(noun)} has ${links}. Remove the wrong ones ${underRemoteIds(noun)}.`;
}

/** The instance offers no quality profile, so nothing could be composed to send. */
export const INSTANCE_OFFERS_NO_QUALITY_PROFILE =
  "Whisparr has no quality profile. Add one in Whisparr's Settings → Profiles.";

/** The instance offers no library root, so nothing could be composed to send. */
export const INSTANCE_OFFERS_NO_ROOT_FOLDER =
  "Whisparr has no root folder. Add one in Whisparr's Settings → Media Management.";

/** The heading in the settings under which the path of a Cove folder in Whisparr is entered. */
export const LIBRARY_PATHS_CARD = "Library paths";

/** The folder this entity's own files sit in has no agreed Whisparr spelling. */
export const NO_AGREED_ROOT_FOR_THIS_ENTITY = `Cove does not know this folder's path in Whisparr. Enter it under "${LIBRARY_PATHS_CARD}" in ${SETTINGS_PATH}.`;

/** Whisparr has no root folder that covers a library path. `fillRefusal` fills the path. */
export const NO_ROOT_FOLDER_FOR_THE_PATH =
  "Whisparr has no root folder for {path}. Add one in Whisparr's Settings → Media Management.";

/** Whisparr no longer has the quality profile the settings name. `fillRefusal` fills the name. */
export const CHOSEN_QUALITY_PROFILE_GONE = `{choice} is no longer in Whisparr. Choose another quality profile in ${SETTINGS_PATH}.`;

/** Whisparr no longer has the root folder the settings name. `fillRefusal` fills the path. */
export const CHOSEN_ROOT_FOLDER_GONE = `{choice} is no longer a root folder in Whisparr. Choose another in ${SETTINGS_PATH}.`;

/** What a refused answer names. A refusal names one of the two at most. */
export interface RefusalNames {
  /** The stored quality profile or root folder that Whisparr no longer has. */
  readonly goneChoice?: string | null;
  /** The library path that has no root folder, as Whisparr spells it. */
  readonly libraryPath?: string | null;
}

/** Fills the `{choice}` or `{path}` slot of a refusal's sentence, where it has one. */
export function fillRefusal(sentence: string, { goneChoice, libraryPath }: RefusalNames): string {
  // A function, because a replacement string gives `$` a meaning and a folder name can hold one.
  return sentence.replace(
    /\{(choice|path)\}/,
    (_, slot) => (slot === "choice" ? goneChoice : libraryPath) ?? "",
  );
}

/** The instance was asked and no whole answer arrived. */
export const COULD_NOT_REACH_WHISPARR =
  "Cove could not reach Whisparr. Check that Whisparr is running.";

/** Reads again a status that did not arrive. */
export const TRY_AGAIN = "Try again";

/** The instance answered and declined. */
export const INSTANCE_REFUSED =
  "Whisparr refused the change. Nothing was changed. The reason is in Whisparr's System → Log Files.";

/** Whisparr answered a read with a refusal. */
export const WHISPARR_REFUSED_THE_READ =
  "Whisparr refused the request. The reason is in Whisparr's System → Log Files.";

/** The instance answered, and the answer was past what this extension reads at once. */
export const INSTANCE_ANSWER_WAS_TOO_LARGE_TO_READ =
  "Whisparr's answer is too large for Cove to read. Reload the page.";

/** Whisparr answered, and its answer does not say which metadata source it uses. */
export const METADATA_SOURCE_NOT_READ = "Cove could not read which metadata source Whisparr uses.";

/** The instance answered, and holds no such entry. */
export const INSTANCE_HOLDS_NO_SUCH_ENTRY = "This is no longer in Whisparr. Reload the page.";

/** The change was accepted, and the read taken straight after it does not report it. */
export const INSTANCE_DID_NOT_REPORT_THE_CHANGE =
  "Whisparr accepted the change but does not show it yet. Reload the page.";

/**
 * A search asked for on an entity Whisparr does not hold. A true statement, not a failure, so it
 * renders differently from a failed request.
 */
export const SEARCH_WITH_NO_ENTRY = "Monitor this scene first.";

/** A missing scene on Whisparr's exclusion list. The Missing tab has no control that removes one. */
export const MISSING_SCENE_IS_EXCLUDED =
  "This scene is excluded in Whisparr. Remove its exclusion there first.";

/**
 * The accessible name of the product's mark, which carries no text of its own.
 *
 * Its own constant rather than one of the two above. Those name text the reader sees on other
 * surfaces, and an edit to either of them must not rename the mark with it.
 */
export const WHISPARR_LOGO_NAME = "Whisparr";

/** What the scene tab says of a scene Whisparr does not have. */
export const SCENE_NOT_ADDED =
  "Whisparr does not have this scene. Add it to monitor it or to search for it.";

/** What the scene tab says of a scene on Whisparr's exclusion list. */
export const SCENE_EXCLUDED =
  "This scene is on Whisparr's exclusion list. Remove the exclusion to add, monitor or search for it.";

/** The scene tab's control that adds the scene. */
export const SCENE_ADD = "Add to Whisparr";

/** The caption under {@link SCENE_ADD}. */
export const SCENE_ADD_DOWNLOADS_NOTHING = "Adding a scene downloads nothing.";

/** The label on the scene tab's quality row, which names the file Whisparr has. */
export const SCENE_FACT_QUALITY = "File quality";

/** The label on the scene tab's profile row. */
export const SCENE_FACT_PROFILE = "Quality profile";

/** The label on the row naming the quality a profile stops upgrading at, in Whisparr's words. */
export const SCENE_FACT_UPGRADES = "Upgrades until";

/** The scene was read and its quality profile was not. */
export const SCENE_PROFILE_NOT_READ = "Cove could not read the quality profile from Whisparr.";

/**
 * What a press on the scene tab can download: the scene again where Cove has a file Whisparr lacks,
 * the scene for the first time where neither has one, or a better file.
 */
export const SCENE_CAN_DOWNLOAD = {
  monitored: {
    again: "Search can download this scene again.",
    first: "Search can download this scene.",
    better: "Search can download a better file, up to the quality in Upgrades until.",
  },
  unmonitored: {
    again: "Monitor and Search can download this scene again.",
    first: "Monitor and Search can download this scene.",
    better: "Monitor and Search can download a better file, up to the quality in Upgrades until.",
  },
} as const;

/** What else Exclude does on a scene Whisparr monitors, after {@link SCENE_CAN_DOWNLOAD}. */
export const SCENE_EXCLUDE_UNMONITORS = "Exclude also unmonitors it.";

// Whisparr's own queue words, in this product's sentence case.
const DOWNLOAD_STAGE: Record<SceneDownloadStage, string> = {
  queued: "Queued",
  downloading: "Downloading",
  paused: "Paused",
  pending: "Pending",
  waitingToImport: "Waiting to import",
  importing: "Importing",
  importBlocked: "Unable to import automatically",
  downloaded: "Downloaded",
  downloadFailed: "Download failed",
  importFailed: "Import failed",
  warning: "Download warning",
};

/** One stage of Whisparr's queue, in its words. */
export function downloadStage(stage: SceneDownloadStage): string {
  return DOWNLOAD_STAGE[stage];
}

/**
 * Where one scene is in Whisparr's queue, such as "Downloading 45%".
 *
 * @param download the stage the server read, with the share of the file that has arrived where
 *   the stage has one
 */
export function downloadLine(download: SceneDownload): string {
  const stage = DOWNLOAD_STAGE[download.stage];
  return download.percent === null ? stage : `${stage} ${String(download.percent)}%`;
}

/** Where Whisparr states why a download or its import went wrong. */
export const DOWNLOAD_REASON_IS_IN_WHISPARR = "The reason is in Whisparr's Activity → Queue.";

/** What to do about a download Whisparr did not import by itself. */
export const DOWNLOAD_NEEDS_A_MANUAL_IMPORT =
  "Whisparr downloaded this scene but did not import it. Finish the import in Whisparr's Activity → Queue.";

/** Heads the scene tab's notice on a file Cove has and Whisparr does not. */
export const SCENE_FILE_NOTICE_TITLE = "Whisparr does not have your file";

/** That notice's text on a scene Whisparr does not monitor. */
export const SCENE_FILE_NOTICE_UNMONITORED =
  "Link it so that Whisparr knows you have this scene. Nothing is downloaded.";

/** That notice's text on a scene Whisparr monitors. */
export const SCENE_FILE_NOTICE_MONITORED =
  "Whisparr downloads this scene again when your indexers offer it. Link your file to stop that.";

/** The scene tab's control that hands the file Cove has to Whisparr's entry for the scene. */
export const SCENE_LINK_MY_FILE = "Link my file";

/** The same control while its job runs. */
export const SCENE_LINKING = "Linking your file";

/** What confirms a search, read back off the instance by the command's own id. */
export const SCENE_SEARCH_IS_WITH_WHISPARR = "Whisparr is searching for this scene.";

/** The same press where Whisparr took the command and the read of it did not name it back. */
export const SCENE_SEARCH_NOT_CONFIRMED =
  "Whisparr accepted the search, but Cove could not confirm it.";

/** What a `{provider}` slot reads as before any page has answered. */
export const THE_METADATA_SOURCE = "the metadata source";

/** The step a Missing-tab failure ends on. The toolbar's Refresh reads the list again. */
export const SELECT_REFRESH_TO_TRY_AGAIN = "Select Refresh to try again.";

/** A missing-check whose provider did not answer. */
export const PROVIDER_UNREACHABLE = `Cove could not reach {provider}. ${SELECT_REFRESH_TO_TRY_AGAIN}`;

/** The first read of the list failed and nothing is on screen. */
export const MISSING_LIST_NOT_LOADED = `Cove could not read this list. ${SELECT_REFRESH_TO_TRY_AGAIN}`;

/** The list read was refused because the account lacks `videos.read`, which Refresh needs too. */
export const MISSING_LIST_NEEDS_VIDEOS_VIEW =
  "Your Cove account cannot read this list. It needs the Videos view permission.";

/** Why Refresh is unavailable while the list is being read again. */
export const MISSING_LIST_IS_BEING_READ = "Cove is reading the list.";

/** A missing-check that succeeded and found nothing missing. Only for a check that did succeed. */
export const NOTHING_MISSING = "You own every scene {provider} has for {entity}.";

/** Nothing missing from a list Whisparr has stopped adding to short of the provider's count. */
export const NOTHING_WHISPARR_LISTS_IS_MISSING = "You own every scene Whisparr has for {entity}.";

/** Nothing missing from a list Whisparr's own exclusions took scenes out of. */
export const NOTHING_MISSING_BUT_EXCLUDED =
  "You own every scene Whisparr has for {entity}, except the ones on its Import List Exclusions.";

/** An empty list for an entity the provider counts no scenes for. */
export const SOURCE_LISTS_NO_SCENES =
  '{provider} has no scenes for {entity}. Check the ID under "Remote IDs" in its Edit dialog.';

/** An empty list while Whisparr lists none of the provider's scenes and its count stopped moving. */
export const SCENES_NOT_ADDED_YET =
  "Whisparr has not added the scenes {provider} has for {entity} yet. Select Refresh later.";

/** An empty list for an entity Whisparr follows for new releases only. */
export const ONLY_NEW_RELEASES_FOLLOWED =
  "Whisparr monitors only new releases for {entity}. The older scenes are on its exclusion list. To get them, select the Whisparr button beside Edit, then select Monitor all scenes. Then remove the scenes in Whisparr's Settings → Import Lists → Import List Exclusions. Then select Refresh & Scan on the studio's page in Whisparr.";

/** Said above the cards for the same entity, whose list never holds the older scenes. */
export const ONLY_NEW_RELEASES_LISTED =
  "Whisparr monitors only new releases for {entity}. Older scenes can be absent from this list.";

/** Cove names no metadata source, so there is nothing to read a catalogue from. */
export const NO_METADATA_PROVIDER_CONFIGURED =
  "Add {provider} in Settings → Data Sources & Data → Metadata Servers.";

/** The entity carries no identifier the provider issued, and its name matched nothing exactly. */
export const NO_PROVIDER_ID_FOR_ENTITY =
  'Cove has no {provider} ID for {entity}. Add it under "Remote IDs" in its Edit dialog.';

/** The page did not say whether it is a studio's or a performer's. */
export const MISSING_PAGE_KIND_UNKNOWN =
  "Cove could not tell which studio or performer this page is for. Reload the page.";

/**
 * Whisparr holds no entry for the entity, so it lists no scenes under it. The surface offers the
 * add that makes the list exist.
 */
export const ENTITY_NOT_IN_WHISPARR =
  "Whisparr does not have {entity}. Add it to see which of its scenes you do not have.";

/**
 * What the add offered beside that sentence does, stated before it is pressed. Not "every scene":
 * Whisparr adds no excluded scene, and its catalogue can stop short of the source's count.
 */
export const ADD_TO_WHISPARR_TRACKS_ONLY =
  "Whisparr adds {entity} and its scenes, and Cove links the files you already have. Nothing is monitored or downloaded.";

/** What a Monitor all scenes row does, on every surface that offers it. */
export const ALL_SCENES_DETAIL = "New and older scenes can download.";

/** What heads the panel of ways the entity can be added. */
export const ADD_TO_WHISPARR = "Add to Whisparr";

/** The control that opens that panel. The ellipsis says nothing is sent on the press. */
export const ADD_TO_WHISPARR_CHOOSE = "Add to Whisparr…";

/** The row that adds the entity for its catalogue alone, named beside the two monitor scopes. */
export const ADD_TO_WHISPARR_WITHOUT_MONITORING = "Add without monitoring";

/** The control that asks Whisparr for the scenes of an entity it already has. */
export const ADD_ALL_SCENES_TO_WHISPARR = "Add all scenes to Whisparr";

/** Either control while its add is in flight. */
export const ADDING_TO_WHISPARR = "Adding…";

/** Cove's own read of the ways to add the entity did not arrive. */
export const ENTRY_OFFER_NOT_READ = "Cove could not read the add options. Try again.";

/** The instance was asked for the entity's scenes and nothing whole arrived. */
export const WHISPARR_CATALOGUE_NOT_READ = `Cove could not read the scenes Whisparr has for {entity}. ${SELECT_REFRESH_TO_TRY_AGAIN}`;

/** The instance listed more scenes for the entity than Cove reads at once. A retry answers the same. */
export const WHISPARR_CATALOGUE_TOO_LARGE =
  "Whisparr lists more scenes for {entity} than Cove can read, so Cove cannot show which are missing.";

/**
 * The instance was asked which scenes it excludes and nothing whole arrived, so the list below
 * carries the scenes this reader excluded as well as the ones missing.
 */
export const WHISPARR_EXCLUSIONS_NOT_READ = `Cove could not read Whisparr's exclusion list. This list can include scenes you excluded. ${SELECT_REFRESH_TO_TRY_AGAIN}`;

/** The instance declares no profile or no root, so no add could be composed. */
export const WHISPARR_HOLDS_NO_ADD_DEFAULTS =
  "Whisparr needs a quality profile and a root folder. Add them in Whisparr's Settings → Profiles and Whisparr's Settings → Media Management.";

/** The add was sent and did not take, said on the control that sent it. */
export const ADD_TO_WHISPARR_DID_NOT_TAKE =
  "Whisparr did not add {entity}. Nothing was changed. Try again.";

/** Whisparr took the change, and the read after it did not show the entity as monitored. */
export const ADD_TO_WHISPARR_NOT_CONFIRMED =
  "Whisparr accepted the change, but Cove could not confirm it. Reload the page.";

/** A title search over the whole catalogue that matched nothing. Renders with a way to clear it. */
export const NO_TITLES_MATCH = "No titles match that search.";

/** A filtered catalogue that matched nothing. */
export const NO_SCENES_MATCH_THESE_FILTERS = "No scenes match these filters.";

/**
 * What a surface says while a run this browser started is still working through something.
 *
 * Names no outcome: the run is still going, and what the instance ends up holding is read when it
 * stops.
 */
export const WORKING_IN_WHISPARR = "Working";

/**
 * The marker saying the instance holds a file, which is drawn beside a state and never instead.
 * Whisparr's own word for a scene it has the file for.
 */
export const MARKER_DOWNLOADED = "Downloaded";

// A video is a scene in Whisparr.
const nounOfCard = (kind: LibraryCardKind) => (kind === "video" ? "scene" : kind);

/** The marker for an entity the instance could not be told which one it is, so was never asked. */
export const MARKER_NOT_LINKED = "No usable ID";

/**
 * What to check for the cards Whisparr was never asked about. A page read does not say whether a
 * card's ID is missing or there are several, so the sentence holds for both.
 *
 * @param kind which kind of card the page holds
 * @param source the source the page was read in, or null where the answer named none
 */
export function noUsableIdHelp(kind: LibraryCardKind, source: MetadataSource | null): string {
  const noun = nounOfCard(kind);
  const check = `Check the IDs ${underRemoteIds(noun)}.`;
  return source === null
    ? check
    : `Whisparr finds ${noun}s only by ${SOURCE_NAME[source]} ID. ${check}`;
}

/**
 * Why one card was never asked about, for its chip's title.
 *
 * @param kind which kind of card the page holds
 * @param source the source the page was read in, or null where the answer named none
 */
export function notLinkedReason(kind: LibraryCardKind, source: MetadataSource | null): string {
  const noun = nounOfCard(kind);
  const lacks =
    source === null
      ? `Cove has no usable ID for this ${noun} from the metadata source Whisparr uses.`
      : `Cove has no usable ${SOURCE_NAME[source]} ID for this ${noun}.`;
  return `${lacks} ${noUsableIdHelp(kind, source)}`;
}

/** The name Cove's list page heads the catalogue tab's toolbar with. */
export const MISSING_TITLE = "Missing";

/** What stands in the empty search box. The search reads titles alone. */
export const MISSING_SEARCH = "Search titles…";

/** The name of the card control that ticks one scene, with the scene's title. */
export function selectSceneName(title: string): string {
  return `Select ${title}`;
}

/** The same control's name once the scene is ticked. */
export function deselectSceneName(title: string): string {
  return `Deselect ${title}`;
}

/** The control the empty state offers that puts the whole catalogue back. */
export const MISSING_CLEAR_FILTERS = "Clear filters";

/** The control it offers beside that one, which drops the title search alone. */
export const MISSING_CLEAR_SEARCH = "Clear search";

/** The two orderings the toolbar offers. Its own button sets the direction. */
export const SORT_BY_RELEASE_DATE = "Release date";

/** @see SORT_BY_RELEASE_DATE */
export const SORT_BY_TITLE = "Title";

/** The control that marks everything the source lists for the entity. */
export const MISSING_MONITOR_ALL = "Monitor all listed";

/** The control beside it that stops Whisparr wanting everything the list holds. */
export const MISSING_UNMONITOR_ALL = "Unmonitor all listed";

/** The selection bar's control that selects every card on the page. */
export const SELECT_SHOWN = "Select shown";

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

/**
 * The name of the card link that opens one scene where its source shows it.
 *
 * @param provider the source the page was read from, or the generic name before it answers
 */
export function openSceneName(title: string, provider: string = THE_METADATA_SOURCE): string {
  return `Open ${title} at ${provider}`;
}

/** The off-screen text after a link that opens a new tab. */
export const OPENS_IN_A_NEW_TAB = "(opens in a new tab)";

/** The name of the Wiki link beside one Whisparr health message, unique per message. */
export function wikiLinkName(message: string): string {
  return `Wiki: ${message} ${OPENS_IN_A_NEW_TAB}`;
}

/** The link that opens an item's own page in Whisparr's web interface, in a new tab. */
export const OPEN_IN_WHISPARR = "Open in Whisparr";

/** The name of the card link that opens one scene's page in Whisparr. */
export function openInWhisparrName(title: string): string {
  return `Open ${title} in Whisparr`;
}

/** A control's name while it is unavailable: the name first, then the reason. */
export function nameWithReason(name: string, reason: string): string {
  return `${name}. ${reason}`;
}

/**
 * `n` with a separator every three digits.
 *
 * Hand-written rather than `Intl.NumberFormat` or `toLocaleString`: a locale-dependent rendering
 * makes the same value read differently in two places. The server's own side of these sentences
 * uses the invariant culture, which produces this same grouping.
 */
export function groupThousands(n: number): string {
  const whole = Math.trunc(Math.abs(n));
  const digits = String(whole);
  let grouped = "";
  for (let i = 0; i < digits.length; i++) {
    if (i > 0 && (digits.length - i) % 3 === 0) grouped += ",";
    grouped += digits[i];
  }
  return n < 0 ? `-${grouped}` : grouped;
}

/**
 * How far Whisparr's list for an entity falls short of the metadata source's.
 *
 * "about" is load-bearing: the second figure is the metadata source's own count of the catalogue,
 * not a promise about how many scenes Whisparr will end with.
 *
 * @param listed how many scenes Whisparr lists for the entity
 * @param counted how many the metadata source counts in the same catalogue
 */
export function catalogueShortfall(listed: number, counted: number): string {
  return listed === 0
    ? `Whisparr has none of the about ${groupThousands(counted)} scenes for {entity}.`
    : `Whisparr has ${groupThousands(listed)} of about ${groupThousands(counted)} scenes for {entity}.`;
}

/** What the tab states while Whisparr can still be adding the entity's scenes. */
export function catalogueCanStillGrow(listed: number, counted: number): string {
  return `${catalogueShortfall(listed, counted)} It can still be adding scenes. This list updates by itself.`;
}

/** Heads the notice over a list Whisparr is not adding the entity's other scenes to. */
export const LIST_IS_INCOMPLETE = "This list is incomplete";

/** The same heading where the metadata source gave no count to compare the list with. */
export const LIST_CAN_BE_INCOMPLETE = "This list can be incomplete";

/** What that notice states in place of the two figures, where the source gave no count. */
export const WHISPARR_DOES_NOT_ADD_EVERY_SCENE =
  "Whisparr is not set to add every scene for {entity}.";

/** The step that notice ends on, for an account that can take it. */
export const ADD_THEM_ALL = "Add them all to see what you are missing.";

/** What the control in that notice does not do. */
export const ADDING_SCENES_DOWNLOADS_NOTHING = "This does not monitor or download anything.";

/** Heads the notice while Whisparr adds the entity's scenes. */
export const WHISPARR_IS_ADDING_SCENES = "Whisparr is adding scenes";

function scenesAddedSoFar(listed: number, expected: number | null): string {
  if (expected !== null) {
    return `${groupThousands(listed)} of about ${groupThousands(expected)} scenes`;
  }
  return counted(listed, "scene");
}

/**
 * How far the add has got.
 *
 * @param listed how many scenes Whisparr lists for the entity
 * @param counted how many the metadata source counts, or null where it gave no count
 */
export function catalogueAddProgress(listed: number, counted: number | null): string {
  return `Whisparr has ${scenesAddedSoFar(listed, counted)} for {entity} so far. This can take several minutes. The list updates by itself.`;
}

/** The videos of an entity that cannot be matched to a scene, for want of the source's ID. */
interface UnmatchedVideos {
  readonly count: number;
  readonly total: number;
}

// "40 of your 153 videos have no {provider} ID".
function videosWithoutAnId({ count, total }: UnmatchedVideos): string {
  return `${groupThousands(count)} of your ${groupThousands(total)} ${total === 1 ? "video" : "videos"} ${count === 1 ? "has" : "have"} no {provider} ID`;
}

/** Why a scene the reader has can be on the list. */
export function unmatchedVideosLine(videos: UnmatchedVideos): string {
  return videos.count === 1
    ? `${videosWithoutAnId(videos)}. Cove cannot match it, so it can show here as missing.`
    : `${videosWithoutAnId(videos)}. Cove cannot match them, so some of them can show here as missing.`;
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
export function canDownloadOwnedScenes(scenes: number, videos: UnmatchedVideos): string {
  return `This can download ${scenes === 1 ? "a scene" : "scenes"} you already have, because ${videosWithoutAnId(videos)}.`;
}

/** The request did not take, said beside the control that sent it. */
export const LIST_EVERY_SCENE_DID_NOT_TAKE = "Whisparr did not add the scenes. Try again.";

/**
 * What the tab states once Whisparr has stopped adding scenes short of the source's count.
 *
 * @param listed how many scenes Whisparr lists for the entity
 * @param counted how many the metadata source counts in the same catalogue
 */
export function catalogueStoppedShort(listed: number, counted: number): string {
  return `${catalogueShortfall(listed, counted)} It does not add scenes that are on its Import List Exclusions.`;
}

/** How many scenes are ticked. */
export function selectionCount(n: number): string {
  return n === 1 ? "1 selected" : `${String(n)} selected`;
}

/** The name the selection panel announces. Its visible header is the product's name alone. */
export function selectionPanelName(n: number): string {
  return `Whisparr, ${selectionCount(n)}`;
}

/** How many entities a choice covers, or nothing where it covers one. */
function entitiesCovered(n: number, kind: WhisparrEntityKind | "scene"): string[] {
  return n === 1 ? [] : [`This covers ${String(n)} ${kind}s.`];
}

/** A count and what it counts, such as "12 scenes". The noun's plural only adds an "s". */
export function counted(count: number, noun: string): string {
  return `${groupThousands(count)} ${noun}${count === 1 ? "" : "s"}`;
}

/** A chosen row and the selection it covers, heading its confirmation and its result. */
export function sceneBatchTitle(verb: SceneBatchVerb, count: number): string {
  return `${VERB_LABEL[verb]} ${verb === "removeExclusion" ? "of " : ""}${counted(count, "scene")}`;
}

/** The same for a row over studios or performers, whose scope and search rows name the scenes. */
export function monitorSelectionTitle(
  row: "newReleases" | "allScenes" | "monitor" | "unmonitor" | "searchAllMonitored",
  count: number,
  kind: WhisparrEntityKind,
): string {
  const covered = counted(count, kind);
  switch (row) {
    case "newReleases":
      return `${SCOPE_FUTURE_SCENES} of ${covered}`;
    case "allScenes":
      return `${SCOPE_ALL_SCENES} of ${covered}`;
    case "searchAllMonitored":
      return `${ACTION_SEARCH_ALL_MONITORED} scenes of ${covered}`;
    default:
      return `${VERB_LABEL[row]} ${covered}`;
  }
}

// One entity's own page shows whether Whisparr has it, and a selection does not.
function addsTheMissingOnes(count: number, kind: WhisparrEntityKind): string[] {
  return count === 1 ? [] : [`Whisparr adds the ${kind}s it does not have.`];
}

/**
 * What the confirmation in front of the wider scope states.
 *
 * Only a studio has a narrower scope to go back to, so only a studio's confirmation says that going
 * back does not undo it.
 *
 * @param count how many entities the choice covers
 * @param kind the kind of entity the choice covers
 */
export function allScenesConfirmation(count: number, kind: WhisparrEntityKind): string {
  return [
    ...addsTheMissingOnes(count, kind),
    "New and older scenes that you do not have download when your indexers offer them. Scenes on Whisparr's exclusion list stay excluded.",
    ...(kind === "studio" ? [`${SCOPE_FUTURE_SCENES} does not stop the older ones.`] : []),
  ].join(" ");
}

/**
 * What the confirmation in front of the whole catalogue states.
 *
 * @param count how many scenes the list holds, across every page, without the owned and excluded
 *   ones, narrowed by the search and the filters in force
 */
export function monitorAllConfirmation(count: number): string {
  return count === 1
    ? "Whisparr monitors the 1 scene in this list and downloads it when your indexers offer it."
    : `Whisparr monitors all ${groupThousands(count)} scenes in this list, across every page, and downloads each one when your indexers offer it.`;
}

/**
 * What the confirmation in front of unmonitoring the whole list states.
 *
 * @param count how many scenes the list holds, across every page, narrowed by the search and the
 *   filters in force
 */
export function unmonitorAllConfirmation(count: number): string {
  return count === 1
    ? "Whisparr stops monitoring the 1 scene in this list. Nothing is deleted."
    : `Whisparr stops monitoring all ${groupThousands(count)} scenes in this list, across every page. Nothing is deleted.`;
}

/** Why the whole-catalogue control is unavailable: the list it would mark is empty. */
export const MONITOR_ALL_HAS_NOTHING_TO_MARK = "This list has no scenes.";

/** Why the same control is unavailable where the list read was refused, which also reads as size 0. */
export const MONITOR_ALL_LIST_NOT_READ = "Cove could not read this list.";

/**
 * What the confirmation in front of the search states.
 *
 * @param count how many entities the choice covers
 * @param kind the kind of entity the choice covers
 */
export function searchAllMonitoredConfirmation(count: number, kind: WhisparrEntityKind): string {
  const covered = count === 1 ? `this ${kind}` : `these ${kind}s`;
  return `Whisparr searches for every scene it monitors for ${covered} and downloads what it finds. That can include better files for scenes you have.`;
}

/**
 * What the confirmation in front of the narrower scope states.
 *
 * @param count how many studios the choice covers
 */
export function newReleasesConfirmation(count: number): string {
  return [
    ...addsTheMissingOnes(count, "studio"),
    `New scenes download when your indexers offer them. Older scenes that Whisparr does not have go on its exclusion list, and ${SCOPE_ALL_SCENES} does not remove them. Older scenes that it already monitors can still download.`,
  ].join(" ");
}

// Cove can have the file of a scene Whisparr has none for.
const DOWNLOADS_AN_OWNED_SCENE_AGAIN =
  "If it does not have your file, it downloads the scene again.";

/** What the confirmation in front of a video selection's monitor states. */
export function sceneBatchMonitorConfirmation(count: number): string {
  return `Whisparr can download ${count === 1 ? "this scene when your indexers offer it" : "these scenes when your indexers offer them"}. ${DOWNLOADS_AN_OWNED_SCENE_AGAIN}`;
}

/** What the confirmation in front of a video selection's search states. */
export function sceneSearchConfirmation(count: number): string {
  return `Whisparr searches for ${count === 1 ? "the scene if it monitors it" : "the scenes that it monitors"} and downloads what it finds. ${DOWNLOADS_AN_OWNED_SCENE_AGAIN}`;
}

/** What the confirmation in front of a Missing-tab selection's search states. */
export function missingSearchConfirmation(count: number): string {
  return [
    ...entitiesCovered(count, "scene"),
    "Whisparr searches for each selected scene that it has and downloads what it finds. That uses indexer traffic and disk.",
  ].join(" ");
}

/** What the confirmation in front of a video selection's exclusion states. */
export function sceneExcludeConfirmation(count: number): string {
  const [these, them] = count === 1 ? ["this scene", "it"] : ["these scenes", "them"];
  return `Whisparr stops monitoring ${these} and does not add ${them} again, even for a monitored studio or performer. No file is deleted. ${VERB_LABEL.removeExclusion} does not monitor ${them} again.`;
}

/** What the confirmation in front of a Missing-tab selection's monitor states. */
export function sceneMonitorConfirmation(count: number): string {
  return [
    ...entitiesCovered(count, "scene"),
    "Whisparr monitors each one it has and downloads it when your indexers offer it.",
  ].join(" ");
}

/** A refresh that failed over content already on screen. */
export const READ_IS_STALE = "Cove could not read this again. These are the last values it read.";

/** A region's content has not arrived yet. */
export const LOADING = "Loading…";

/**
 * An address field holds no scheme Cove can send a request over.
 *
 * @param field the field's own label
 */
export function fullAddressNeeded(field: string): string {
  return `Enter the full ${field}, with http:// or https://.`;
}

/** A key Whisparr turned down, stated beside the key field, whose helper says where the key is. */
export const KEY_REFUSED = "Whisparr refused the API key.";

/** The same, said on a page that is not the settings page. */
export const KEY_REFUSED_ELSEWHERE = `${KEY_REFUSED} Copy the key from Whisparr's Settings → General into ${SETTINGS_PATH}.`;

const LOOPBACK_ADDRESS = /^https?:\/\/(localhost|127\.\d+\.\d+\.\d+|\[::1\])(?=[:/]|$)/i;

/**
 * A connection failure, worded the same for the connection test and for the stored setup check.
 *
 * @param reason why the connection failed
 * @param address the address Cove tried, or null where the surface does not hold it
 */
export function connectionFailure(
  reason: "unreachable" | "keyRejected" | "notWhisparr",
  address: string | null,
): string {
  switch (reason) {
    case "unreachable":
      if (address === null) {
        return "Cove could not reach Whisparr. Start Whisparr, or correct the address.";
      }
      return LOOPBACK_ADDRESS.test(address)
        ? `Cove could not reach Whisparr at ${address}. That address is the computer or container Cove runs in. If Whisparr runs in another one, enter its container name or IP address.`
        : `Whisparr did not answer at ${address}. Check that it is running.`;
    case "keyRejected":
      return `${KEY_REFUSED} Copy the API key from Whisparr's Settings → General.`;
    case "notWhisparr":
      return `${address ?? "The Whisparr address"} is not the Whisparr API. Check the address and any URL base.`;
  }
}

/**
 * What each setup check is called, on the checklist and in the reason a control states. The
 * server's refusals name the checks the same way.
 */
export const SETUP_CHECK_NAME: Record<SetupCheckKind, string> = {
  connection: "Whisparr connection",
  metadataSource: "Metadata source",
  metadataServer: "Cove metadata server",
  rootFolders: "Root folder",
  renaming: "File renaming",
  hardLinks: "Hard links",
  libraryWritable: "Library write access",
  callback: "Import webhook",
  monitorNewItems: "Monitor New Items",
};

/**
 * What to change, for each reason a setup check fails or warns, in one line. Total by type, so a
 * reason added to the wire enum fails this build. Stated on the settings page beside Check again,
 * so no sentence asks for a fresh check.
 */
export const SETUP_FAILURE: Record<SetupFailureReason, string> = {
  notConfigured: "Enter Whisparr's address and API key.",
  unreachable: connectionFailure("unreachable", null),
  keyRejected: connectionFailure("keyRejected", null),
  notWhisparr: connectionFailure("notWhisparr", null),
  versionNotManaged: "The address answers as an app other than Whisparr v5. Connect Whisparr v5.",
  sourceUnread: `Finish the first-time setup in Whisparr and select ${SOURCE_NAME.stashDb} or ${SOURCE_NAME.thePornDb}.`,
  rootsUnreadable: "Cove could not read Whisparr's root folders.",
  noRootFolders: "Add a root folder in Whisparr's Settings → Media Management.",
  rootNotInCoveLibrary:
    "Add this folder in Settings → Library → Paths & Storage, or remove it from Whisparr's root folders.",
  renameFoldersOn:
    'Select "Show Advanced" and turn off "Automatically Rename Folders and Files" in Whisparr\'s Settings → Media Management. It moves linked files out of the folders Cove made for them.',
  renameFoldersUnreadable:
    'Cove could not read Whisparr\'s "Automatically Rename Folders and Files" setting.',
  renamingOn:
    'Renamer and Whisparr both rename files. Turn off "Rename Scenes" and "Rename Movies" in Whisparr\'s Settings → Media Management.',
  renamingUnreadable: "Renamer is on, and Cove could not read whether Whisparr renames files too.",
  hardLinksOff:
    'Turn on "Use Hardlinks instead of Copy" in Whisparr\'s Settings → Media Management.',
  hardLinksUnreadable: "Cove could not read Whisparr's hard-link setting.",
  notWritable:
    "Cove cannot write in this library path. Give the user Cove runs as write access to it. In Docker, run Cove as the user that owns the folder.",
  linkRefused:
    "Cove can write here, but this drive does not allow hard links. Move the library to a drive that does.",
  notRegistered: "Whisparr does not have Cove's import webhook yet.",
  registrationUnreadable: "Cove could not read Whisparr's connections.",
  noMetadataServer:
    "Cove holds imports until you add a metadata server in Settings → Data Sources & Data → Metadata Servers. The endpoint is https://stashdb.org/graphql for StashDB, or https://theporndb.net/graphql for ThePornDB.",
  monitorNewItemsOff:
    'Turn on "Monitor New Items" in Whisparr\'s Settings → General so that Whisparr downloads new scenes.',
  monitorNewItemsUnreadable: 'Cove could not read Whisparr\'s "Monitor New Items" setting.',
};

/**
 * A root folder that matched no library path, where a library path's own reading says why. The
 * folder prompt under the check lists that library path, so a stated path can settle it.
 */
export const SETUP_ROOT_NEEDS_A_STATED_PATH =
  "Cove does not know which of its library paths this is. Enter the missing path below.";

/**
 * A root folder that matched no library path while a library path held no scanned video, so Cove
 * could not ask Whisparr about that path. It replaces the root folder sentence: a stated path is
 * refused for the same reason.
 */
export const SETUP_ROOT_AWAITS_A_SCANNED_VIDEO =
  "Cove needs one scanned video to find this folder. See Library paths below.";

/** What the setup card marks a check that warns with. */
export const SETUP_WARNING = "Warning";

/** What the setup card marks a check that failed with. */
export const SETUP_FAILED = "Failed";

/**
 * The disclosure holding the checks that passed.
 *
 * @param when how long ago the checks ran, as the page words an age
 */
export function setupPassedChecks(count: number, when: string): string {
  return `${counted(count, "check")} passed ${when}`;
}

/** Heads the setup card until the setup is finished. */
export const SETUP_TITLE = "Set up Whisparr Sync";

/** Heads the setup card when the connection of a finished setup fails. */
export const SETUP_STOPPED = "Whisparr Sync has stopped";

/** The control that runs every check again. */
export const SETUP_CHECK_AGAIN = "Check again";

/** The checks have not answered yet. */
export const SETUP_IS_BEING_CHECKED = "Checking the Whisparr Sync setup";

/** The checks did not answer, said on the settings page, where Check again sits. */
export const SETUP_COULD_NOT_BE_READ =
  "Cove could not check the Whisparr Sync setup. Select Check again.";

/** The checks did not answer, said off the settings page, where no Check again control is. */
export const SETUP_COULD_NOT_BE_READ_ELSEWHERE =
  "Cove could not check the Whisparr Sync setup. Reload the page.";

/** The checks were refused because the account lacks `videos.read`, which reading again needs too. */
export const SETUP_NEEDS_VIDEOS_VIEW =
  "Your Cove account cannot read the Whisparr Sync setup. It needs the Videos view permission.";

/**
 * Why a control that changes Whisparr is unavailable to an account without `extensions.configure`,
 * which every route that changes Whisparr requires whatever the setup.
 */
export const CHANGE_NEEDS_CONFIGURE_PERMISSION =
  "Your Cove account cannot change Whisparr. It needs permission to configure extensions.";

/** The checks ran again, and that run did not answer. */
export const SETUP_CHECK_AGAIN_FAILED =
  "Cove could not run the checks again. This is the last result.";

/**
 * Why a control that changes Whisparr is unavailable while a setup check fails.
 *
 * @param kind the first check that failed, or undefined where the answer named none
 * @param reason why that check failed, or null where the answer named none
 */
export function setupIncompleteReason(
  kind: SetupCheckKind | undefined,
  reason: SetupFailureReason | null = null,
): string {
  if (kind === "connection") {
    if (reason === "unreachable") return COULD_NOT_REACH_WHISPARR;
    return reason === "keyRejected" ? KEY_REFUSED_ELSEWHERE : NO_INSTANCE_CONNECTED;
  }
  if (kind === undefined) {
    return `Whisparr Sync setup is not finished. Finish the setup in ${SETTINGS_PATH}.`;
  }
  return `Whisparr Sync setup is not finished. The ${SETUP_CHECK_NAME[kind]} check failed. Finish the setup in ${SETTINGS_PATH}.`;
}

/**
 * Why a control on the settings page is unavailable while a setup check fails. The page lists the
 * check itself, so this names no way to it.
 *
 * @param kind the first check that failed, or undefined where the answer named none
 */
export function unavailableUntilCheckPasses(kind: SetupCheckKind | undefined): string {
  return kind === undefined
    ? "Unavailable until every setup check passes."
    : `Unavailable until the ${SETUP_CHECK_NAME[kind]} check passes.`;
}

/** Why the server refused a run: a setup check failed when it was asked. In the server's order. */
export const SETUP_INCOMPLETE_REFUSED = `Nothing was changed. Whisparr Sync setup is not finished. Finish the setup in ${SETTINGS_PATH}.`;
