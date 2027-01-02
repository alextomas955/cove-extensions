import type {
  LibraryCardKind,
  MetadataSource,
  SceneBatchVerb,
  SceneDownloadStage,
  SetupCheckKind,
  SetupFailureReason,
  WhisparrEntityKind,
} from "../../wire";

/** The verbs of one scene. A sync and a search for better files cover a selection. */
export type SceneVerb = "add" | Exclude<SceneBatchVerb, "sync" | "searchBetterFiles">;

export type EntityNoun = "scene" | WhisparrEntityKind;

/** Also in the job title. The scene tab's add has a label of its own. */
export const VERB_LABEL: Record<SceneBatchVerb, string> = {
  sync: "Sync my scenes",
  monitor: "Monitor",
  unmonitor: "Unmonitor",
  search: "Search",
  exclude: "Exclude",
  removeExclusion: "Remove exclusion",
  searchBetterFiles: "Search for better files",
};

export const SYNC_MY_SCENES_DETAIL =
  "Adds your scenes to Whisparr and links your files. Nothing is downloaded.";

/** One name for each state, wherever a state appears. */
export const STATE_MONITORED = "Monitored";

export const STATE_UNMONITORED = "Unmonitored";

export const STATE_NOT_ADDED = "Not added";

export const STATE_EXCLUDED = "Excluded";

export const STATE_STATUS_UNKNOWN = "Unknown";

export function statusNotRead(noun: EntityNoun): string {
  return `Cove could not read this ${noun} from Whisparr.`;
}

export const STATUS_NEEDS_VIDEOS_VIEW =
  "Your Cove account cannot read Whisparr status. It needs the Videos view permission.";

/**
 * Also for a change that did not reach Whisparr. The failure can be in Cove's own route, so
 * Whisparr is not named, and Whisparr can still have made the change.
 */
export const CHANGE_DID_NOT_FINISH = "Cove could not finish the change. Try again.";

export const JOB_WAITS_FOR_OTHERS = "The job waits for other jobs.";

export const RUN_IS_WAITING = `${JOB_WAITS_FOR_OTHERS} Its result will be in Settings → Operations → Jobs.`;

export const RUN_IS_RUNNING =
  "The job is running. Its result will be in Settings → Operations → Jobs.";

/** @param part in the words of the job, such as "Adding scenes, 40 of 128." */
export function syncIsRunning(part: string): string {
  return `${part} You can leave this page.`;
}

export const MORE_REASONS = "More reasons are in Settings → Operations → Jobs.";

/** For a job that reported no result line of its own. */
export const RUN_FINISHED = "The job finished. The result is in Settings → Operations → Jobs.";

/** For a job that reported no reason of its own. */
export const RUN_DID_NOT_FINISH =
  "The job stopped before it finished. The reason is in Settings → Operations → Jobs.";

export const RUN_WAS_CANCELLED = "The job was cancelled.";

/** Cove no longer answers for the job, which can still run. */
export const RUN_RESULT_NOT_READ =
  "Cove could not read the job's result. Check Settings → Operations → Jobs.";

export const SCOPE_FUTURE_SCENES = "Monitor new releases";

export const NEW_RELEASES_DETAIL =
  "New scenes can download. Older scenes are added without monitoring.";

export const SCOPE_ALL_SCENES = "Monitor all scenes";

/** Cove answered a press that starts a job, and started none. */
export const RUN_WAS_NOT_STARTED = "Cove could not start the job. Try again.";

/** The same press with no answer. The job can still run. */
export const RUN_START_NOT_CONFIRMED =
  "Cove could not confirm that the job started. Check Settings → Operations → Jobs.";

export const BULK_CLOSE = "Close";

export const CANCEL = "Cancel";

export function tooManySelected(kind: LibraryCardKind, max: number) {
  return {
    title: `Too many ${nounOfCard(kind)}s selected`,
    body: `Select ${groupThousands(max)} or fewer.`,
  };
}

export const WAITING_FOR_WHISPARR = "Cove is waiting for Whisparr.";

/** Drawn as a link outside the settings page. */
export const SETTINGS_PATH = "Settings → Extensions → Whisparr Sync";

/** `/settings/` plus the tab key the manifest declares. */
export const SETTINGS_HREF = "/settings/whisparr-sync";

/** The view parameter that `WaitingView` opens under. */
export const WAITING_VIEW = "waiting";

export const WAITING_HREF = `${SETTINGS_HREF}?view=${WAITING_VIEW}`;

/** For a page that is not the settings page. */
export const NO_INSTANCE_CONNECTED = `Whisparr is not connected. Connect it in ${SETTINGS_PATH}.`;

export function callerMayNotRead(noun: EntityNoun): string {
  return `Your Cove account does not have access to this ${noun}.`;
}

export function callerMayNotReach(noun: EntityNoun): string {
  return `${callerMayNotRead(noun)} Nothing was changed.`;
}

function editPlaceOf(noun: EntityNoun): string {
  return noun === "scene" ? "the video's Edit tab" : `the ${noun}'s Edit dialog`;
}

// A tab takes "on", a dialog takes "in".
export function underRemoteIds(noun: EntityNoun): string {
  return `under "Remote IDs" ${noun === "scene" ? "on" : "in"} ${editPlaceOf(noun)}`;
}

export const SOURCE_NAME: Record<MetadataSource, string> = {
  stashDb: "StashDB",
  thePornDb: "ThePornDB",
};

/** @param source null where the answer named none */
export function sourceName(source: MetadataSource | null): string {
  return source === null ? "the metadata source" : SOURCE_NAME[source];
}

// Cove keeps the IDs of a scene on its video.
const holderOf = (noun: EntityNoun) => (noun === "scene" ? "video" : noun);

/** @param source null where the answer named none */
export function noLinkFromTheInstanceSource(
  noun: EntityNoun,
  source: MetadataSource | null,
): string {
  if (source === null) {
    return `This ${holderOf(noun)} has no ID from the metadata source Whisparr uses. Add it ${underRemoteIds(noun)}.`;
  }
  const name = SOURCE_NAME[source];
  return `This ${holderOf(noun)} has no ${name} ID. Whisparr finds ${noun}s only by ${name} ID. Add it ${underRemoteIds(noun)}.`;
}

export function severalIdsFrom(noun: EntityNoun, source: string): string {
  return `This ${holderOf(noun)} has more than one ${source} ID. Remove the wrong ones ${underRemoteIds(noun)}.`;
}

/** @param source null where the answer named none */
export function severalLinksFromTheInstanceSource(
  noun: EntityNoun,
  source: MetadataSource | null,
): string {
  return source === null
    ? `This ${holderOf(noun)} has IDs from the metadata source Whisparr uses that disagree. Remove the wrong ones ${underRemoteIds(noun)}.`
    : severalIdsFrom(noun, SOURCE_NAME[source]);
}

export const INSTANCE_OFFERS_NO_QUALITY_PROFILE =
  "Whisparr has no quality profile. Add one in Whisparr's Settings → Profiles.";

export const INSTANCE_OFFERS_NO_ROOT_FOLDER =
  "Whisparr has no root folder. Add one in Whisparr's Settings → Media Management.";

export const LIBRARY_PATHS_CARD = "Library paths";

export const NO_AGREED_ROOT_FOR_THIS_ENTITY = `Cove does not know where this folder is in Whisparr. See "${LIBRARY_PATHS_CARD}" in ${SETTINGS_PATH}.`;

/** `fillRefusal` fills the path. */
export const NO_ROOT_FOLDER_FOR_THE_PATH =
  "Whisparr has no root folder for {path}. Add one in Whisparr's Settings → Media Management.";

/** `fillRefusal` fills the name. */
export const CHOSEN_QUALITY_PROFILE_GONE = `{profile} is no longer in Whisparr. Choose another quality profile in ${SETTINGS_PATH}.`;

/** A refusal names one of the two at most. */
export interface RefusalNames {
  readonly goneQualityProfile?: string | null;
  /** As Whisparr spells it. */
  readonly libraryPath?: string | null;
}

export function fillRefusal(
  sentence: string,
  { goneQualityProfile, libraryPath }: RefusalNames,
): string {
  // A function, because a replacement string gives `$` a meaning and a folder name can hold one.
  return sentence.replace(
    /\{(profile|path)\}/,
    (_, slot) => (slot === "profile" ? goneQualityProfile : libraryPath) ?? "",
  );
}

export const COULD_NOT_REACH_WHISPARR =
  "Cove could not reach Whisparr. Check that Whisparr is running.";

export const TRY_AGAIN = "Try again";

export const INSTANCE_REFUSED =
  "Whisparr refused the change. Nothing was changed. The reason is in Whisparr's System → Log Files.";

export const VIDEO_IS_A_MOVIE = "This video is a movie. Reload the page.";

export const CHANGE_WAS_REFUSED =
  "Whisparr refused the change. The reason is in Whisparr's System → Log Files.";

export const METADATA_SOURCE_NOT_READ = "Cove could not read which metadata source Whisparr uses.";

export const INSTANCE_HOLDS_NO_SUCH_ENTRY = "This is no longer in Whisparr. Reload the page.";

export const INSTANCE_DID_NOT_REPORT_THE_CHANGE =
  "Cove could not confirm the change in Whisparr. Reload the page.";

/** The two names are the labels in Whisparr. */
export const START_DATE_HAS_NO_TAG =
  'Cove could not fill in the tag names that Monitor new releases needs. In Whisparr\'s Settings → General, enter one under "Exclude Studio\'s after date Scenes Tag" and one under "Exclude Performer\'s after date Scenes Tag", then try again.';

export const WHISPARR_REFUSED_THE_READ =
  "Whisparr refused the request. The reason is in Whisparr's System → Log Files.";

export const INSTANCE_ANSWER_WAS_TOO_LARGE_TO_READ =
  "Whisparr's answer is too large for Cove to read.";

export const WHISPARR_LOGO_NAME = "Whisparr";

/** In Whisparr's own words, with this extension's sentence case. */
export const DOWNLOAD_STAGE: Record<SceneDownloadStage, string> = {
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

export function downloadsNeedADecision(count: number): string {
  return `${counted(count, "download")} ${count === 1 ? "needs" : "need"} a decision`;
}

export const REVIEW = "Review";

export const SCENE_SEARCH_IS_WITH_WHISPARR = "Whisparr is searching for this scene.";

export const ALL_SCENES_DETAIL = "New and older scenes can download.";

/** Names no outcome, because the run is still going. */
export const WORKING_IN_WHISPARR = "Working";

/** Drawn beside a state, never instead of one. */
export const MARKER_DOWNLOADED = "Downloaded";

// A video is a scene in Whisparr.
export const nounOfCard = (kind: LibraryCardKind) => (kind === "video" ? "scene" : kind);

/** Whisparr was never asked about the entity. */
export const MARKER_NOT_LINKED = "No usable ID";

export const OPENS_IN_A_NEW_TAB = "(opens in a new tab)";

export const DISMISS = "Dismiss";

export const OPEN_IN_WHISPARR = "Open in Whisparr";

/** @param reason as Whisparr wrote it, so nothing is added after it */
export function whisparrsReason(reason: string): string {
  return `Whisparr's reason: ${reason}`;
}

/** Not the locale formatter, so an instant reads the same everywhere. */
const MONTHS = ["Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec"];

/** The user's calendar day, not UTC's. */
export function dayOf(instant: Date): string {
  return `${String(instant.getDate())} ${MONTHS[instant.getMonth()]} ${String(instant.getFullYear())}`;
}

export function nameWithReason(name: string, reason: string): string {
  return name.endsWith("…") ? `${name} ${reason}` : `${name}. ${reason}`;
}

/** In one locale, so a number reads the same everywhere. */
export function groupThousands(n: number): string {
  return n.toLocaleString("en-US");
}

/** The visible header is only "Whisparr". */
export function selectionPanelName(n: number): string {
  return `Whisparr, ${String(n)} selected`;
}

/** The plural only adds an "s". */
export function counted(count: number, noun: string): string {
  return `${groupThousands(count)} ${noun}${count === 1 ? "" : "s"}`;
}

/** "a", "a and b", "a, b and c". */
export function listWithAnd(items: readonly string[]): string {
  return items.length === 1 ? items[0] : `${items.slice(0, -1).join(", ")} and ${items.at(-1)}`;
}

export const ALL_SCENES_CONFIRMATION = `Whisparr downloads all that you do not have, when your indexers offer them. Choosing ${SCOPE_FUTURE_SCENES} later does not stop this.`;

export const SCENES_WAIT_FOR_A_RESUME =
  "Downloads are paused in Whisparr. These scenes wait until downloads resume.";

const CAN_BE_THOUSANDS = "There can be thousands of scenes.";

/** @param source null where it was not read */
export function countingScenes(source: MetadataSource | null): string {
  return `${CAN_BE_THOUSANDS} Cove is counting them on ${sourceName(source)}.`;
}

export const COUNTING_FAILED = `${CAN_BE_THOUSANDS} Cove could not count them.`;

export function scenesListed({
  source,
  scenes,
  asked,
  leftOut,
  kind,
}: {
  readonly source: MetadataSource | null;
  readonly scenes: number;
  readonly asked: number;
  /** How many of those asked about are not in the number. */
  readonly leftOut: number;
  readonly kind: WhisparrEntityKind;
}): string {
  const inNumber = asked - leftOut;
  const one = kind === "studio" ? "for this studio" : "with this performer";
  const covered = asked === 1 ? one : `for ${counted(inNumber, kind)}`;
  // ThePornDB counts each performer alone, so a scene with two of them is in the number twice.
  const atMost = source === "thePornDb" && kind === "performer" && inNumber > 1 ? "up to " : "";
  const others = leftOut === 1 ? "one" : groupThousands(leftOut);
  const rest = leftOut === 0 ? "" : ` Cove could not count the other ${others}.`;
  return `${sourceName(source)} lists ${atMost}${counted(scenes, "scene")} ${covered}.${rest}`;
}

export function newReleasesConfirmation(count: number, kind: WhisparrEntityKind): string {
  return [
    // An entity's own page shows whether Whisparr has it, and a selection does not.
    ...(count === 1 ? [] : [`Whisparr adds the ${kind}s it does not have.`]),
    "New scenes download when your indexers offer them. Whisparr adds older scenes without monitoring them. For this it needs a tag name in its settings. If there is none, Cove fills one in. Older scenes that Whisparr already monitors can still download.",
  ].join(" ");
}

export const QUALITY_PROFILE = "Quality profile";

export const QUALITY_PROFILES_NOT_READ = "Cove could not read the quality profiles from Whisparr.";

/** @param cutoff null where the profile allows no upgrades */
export function profileUpgrades(cutoff: string | null): string {
  return cutoff === null ? "No upgrades" : `Upgrades until ${cutoff}`;
}

/** @param use what Whisparr uses the profile for */
export function profileChanged(name: string, use: string): string {
  return `${QUALITY_PROFILE}: ${name}. ${use}`;
}

export function profileGone(name: string): string {
  return `Nothing was changed. ${name} is no longer in Whisparr. Choose another quality profile.`;
}

export const PROFILE_REFUSED = `Nothing was changed. ${WHISPARR_REFUSED_THE_READ}`;

export const READ_IS_STALE = "Cove could not read this again. These are the last values it read.";

export const LOADING = "Loading…";

export const KEY_REFUSED = "Whisparr refused the API key.";

const UPDATE_WHISPARR = "Update Whisparr to the latest version.";

export const WHISPARR_TOO_OLD = `Whisparr is too old for Whisparr Sync. ${UPDATE_WHISPARR}`;

/** Names the version that a connection test found. */
export function whisparrVersionTooOld(version: string): string {
  return `Whisparr ${version} is too old for Whisparr Sync. ${UPDATE_WHISPARR}`;
}

/** For a page that is not the settings page. */
export const KEY_REFUSED_ELSEWHERE = `${KEY_REFUSED} Copy the key from Whisparr's Settings → General into ${SETTINGS_PATH}.`;

/** The server's refusals name the checks the same way. */
export const SETUP_CHECK_NAME: Record<SetupCheckKind, string> = {
  connection: "Whisparr connection",
  metadataSource: "Metadata source",
  metadataServer: "Cove metadata server",
  rootFolders: "Root folder",
  renaming: "File renaming",
  sceneFolders: "Scene folders",
  hardLinks: "Hard links",
  callback: "Import webhook",
  monitorNewItems: "Monitor New Items",
  titleSearch: "Title search",
};

export const SETUP_IS_BEING_CHECKED = "Checking the Whisparr Sync setup";

/** For a page with no Check again control. */
export const SETUP_COULD_NOT_BE_READ_ELSEWHERE =
  "Cove could not check the Whisparr Sync setup. Reload the page.";

export const SETUP_NEEDS_VIDEOS_VIEW =
  "Your Cove account cannot read the Whisparr Sync setup. It needs the Videos view permission.";

/** For a control on an ordinary page of Cove, whatever the setup. */
export const CHANGE_NEEDS_USE_PERMISSION =
  "Your Cove account cannot change Whisparr. It needs permission to use Whisparr Sync.";

/** For a control on the settings page. */
const CHANGE_NEEDS_CONFIGURE_PERMISSION =
  "Your Cove account cannot do this. It needs permission to configure extensions.";

/**
 * @param kind undefined where the answer named no check
 * @param reason null where the answer named none
 */
export function setupIncompleteReason(
  kind: SetupCheckKind | undefined,
  reason: SetupFailureReason | null,
): string {
  if (kind === "connection") {
    if (reason === "unreachable") return COULD_NOT_REACH_WHISPARR;
    if (reason === "versionTooOld") return WHISPARR_TOO_OLD;
    return reason === "keyRejected" ? KEY_REFUSED_ELSEWHERE : NO_INSTANCE_CONNECTED;
  }
  if (kind === undefined) {
    return `Whisparr Sync setup is not finished. Finish the setup in ${SETTINGS_PATH}.`;
  }
  return `Whisparr Sync setup is not finished. The ${SETUP_CHECK_NAME[kind]} check failed. Finish the setup in ${SETTINGS_PATH}.`;
}

const REMOVAL_NEEDS_FILES_DELETE =
  "Nothing was changed. Your Cove account cannot remove downloads. It needs the Files delete permission.";

/** A setup check failed when the server was asked. In the server's order. */
export const SETUP_INCOMPLETE_REFUSED = `Nothing was changed. Whisparr Sync setup is not finished. Finish the setup in ${SETTINGS_PATH}.`;

/** @param canResume whether the account can resume them itself */
export function resumeAdvice(canResume: boolean): string {
  return canResume
    ? `Resume them in ${SETTINGS_PATH}.`
    : "Someone who can change the Whisparr Sync settings can resume them.";
}

export function searchWhilePaused(canResume: boolean): string {
  return `Nothing was searched, because downloads are paused. ${resumeAdvice(canResume)}`;
}

/** @param title null where the caller may not see the video */
export function mayHaveScene(title: string | null, provider: string): string {
  const video = title === null ? "A video in your library" : `The video "${title}"`;
  return `You may already have this scene. ${video} has the same file fingerprint, but no ${provider} ID.`;
}

export const OPEN_THE_VIDEO = "Open the video";

export const PRESS_WAS_REFUSED = {
  setup: SETUP_INCOMPLETE_REFUSED,
  unreachable: `Nothing was changed. ${COULD_NOT_REACH_WHISPARR}`,
  usePermission: CHANGE_NEEDS_USE_PERMISSION,
  configurePermission: CHANGE_NEEDS_CONFIGURE_PERMISSION,
  filesDeletePermission: REMOVAL_NEEDS_FILES_DELETE,
};

export function sceneExcludeConfirmation(count: number): string {
  const [these, them] = count === 1 ? ["this scene", "it"] : ["these scenes", "them"];
  return `Whisparr stops monitoring ${these} and does not add ${them} again, even for a monitored studio or performer. No file is deleted. ${VERB_LABEL.removeExclusion} does not monitor ${them} again. If Whisparr does not have ${them}, a monitored studio or performer can then add ${them} again, monitored.`;
}
