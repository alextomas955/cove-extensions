/** The product's specified sentences. */
import type {
  LibraryCardKind,
  MetadataSource,
  SceneBatchVerb,
  SceneDownloadStage,
  SetupCheckKind,
  SetupFailureReason,
  WhisparrEntityKind,
} from "../../wire";

/** What a sentence calls an entity. */
export type EntityNoun = "scene" | WhisparrEntityKind;

/**
 * Each scene verb's label on the surfaces that offer it and in its job title. The scene tab's add
 * is the exception, with a label of its own.
 */
export const VERB_LABEL: Record<SceneBatchVerb, string> = {
  add: "Add",
  monitor: "Monitor",
  unmonitor: "Unmonitor",
  search: "Search",
  exclude: "Exclude",
  removeExclusion: "Remove exclusion",
};

/**
 * The five names an entity's Whisparr state goes by, wherever one appears.
 *
 * Reusing one for a different meaning in another view changes what the product means by a state.
 */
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
 * A change whose answer was lost, or that did not reach Whisparr. The failure can be in Cove's own
 * route, so Whisparr is not named. Whisparr can still have made the change, so the sentence does not
 * say that nothing was changed.
 */
export const CHANGE_DID_NOT_FINISH = "Cove could not finish the change. Try again.";

export const JOB_WAITS_FOR_OTHERS = "The job waits for other jobs.";

export const RUN_IS_WAITING = `${JOB_WAITS_FOR_OTHERS} Its result will be in Settings → Operations → Jobs.`;

export const RUN_IS_RUNNING =
  "The job is running. Its result will be in Settings → Operations → Jobs.";

/** A job that completed and reported no result line of its own. */
export const RUN_FINISHED = "The job finished. The result is in Settings → Operations → Jobs.";

/** A job that failed and reported no reason of its own. */
export const RUN_DID_NOT_FINISH =
  "The job stopped before it finished. The reason is in Settings → Operations → Jobs.";

export const RUN_WAS_CANCELLED = "The job was cancelled.";

/** A job whose status Cove no longer answers for. It can still run. */
export const RUN_RESULT_NOT_READ =
  "Cove could not read the job's result. Check Settings → Operations → Jobs.";

export const SCOPE_FUTURE_SCENES = "Monitor new releases";

/** What the narrower scope does to the older scenes, stated where the scope is chosen. */
export const NEW_RELEASES_ONLY_EXCLUDES_OLDER_SCENES =
  "New scenes can download. Older scenes go on Whisparr's exclusion list.";

export const SCOPE_ALL_SCENES = "Monitor all scenes";

/** Cove answered a press that starts a job, and started none. */
export const RUN_WAS_NOT_STARTED = "Cove could not start the job. Try again.";

/** The same press with no answer. The job can still run. */
export const RUN_START_NOT_CONFIRMED =
  "Cove could not confirm that the job started. Check Settings → Operations → Jobs.";

export const BULK_CLOSE = "Close";

export function tooManySelected(kind: LibraryCardKind, max: number) {
  return {
    title: `Too many ${nounOfCard(kind)}s selected`,
    body: `Select ${groupThousands(max)} or fewer.`,
  };
}

export const WAITING_FOR_WHISPARR = "Cove is waiting for Whisparr.";

/** Where the settings page sits in Cove's menus. A sentence outside that page draws it as a link. */
export const SETTINGS_PATH = "Settings → Extensions → Whisparr Sync";

/** Where Cove serves that page: `/settings/` plus the tab key the manifest declares. */
export const SETTINGS_HREF = "/settings/whisparr-sync";

/** Nothing is connected, said on a page that is not the settings page. */
export const NO_INSTANCE_CONNECTED = `Whisparr is not connected. Connect it in ${SETTINGS_PATH}.`;

/** Said where a read was refused. */
export function callerMayNotRead(noun: EntityNoun): string {
  return `Your Cove account does not have access to this ${noun}.`;
}

/** Said where an action was refused. */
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

// Cove keeps the IDs of a scene on its video.
const holderOf = (noun: EntityNoun) => (noun === "scene" ? "video" : noun);

/** @param source the instance's source, or null where the answer named none */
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

/** @param source the source as a reader knows it, such as StashDB */
export function severalIdsFrom(noun: EntityNoun, source: string): string {
  return `This ${holderOf(noun)} has more than one ${source} ID. Remove the wrong ones ${underRemoteIds(noun)}.`;
}

/** @param source the instance's source, or null where the answer named none */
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

export const NO_AGREED_ROOT_FOR_THIS_ENTITY = `Cove does not know this folder's path in Whisparr. Enter it under "${LIBRARY_PATHS_CARD}" in ${SETTINGS_PATH}.`;

/** `fillRefusal` fills the path. */
export const NO_ROOT_FOLDER_FOR_THE_PATH =
  "Whisparr has no root folder for {path}. Add one in Whisparr's Settings → Media Management.";

/** `fillRefusal` fills the name. */
export const CHOSEN_QUALITY_PROFILE_GONE = `{profile} is no longer in Whisparr. Choose another quality profile in ${SETTINGS_PATH}.`;

/** What a refused answer names. A refusal names one of the two at most. */
export interface RefusalNames {
  /** The stored quality profile that Whisparr no longer has. */
  readonly goneQualityProfile?: string | null;
  /** The library path that has no root folder, as Whisparr spells it. */
  readonly libraryPath?: string | null;
}

/** Fills the `{profile}` or `{path}` slot of a refusal's sentence, where it has one. */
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

/** An action on a studio or performer page that Whisparr declined. */
export const CHANGE_WAS_REFUSED =
  "Whisparr refused the change. The reason is in Whisparr's System → Log Files.";

export const METADATA_SOURCE_NOT_READ = "Cove could not read which metadata source Whisparr uses.";

export const INSTANCE_HOLDS_NO_SUCH_ENTRY = "This is no longer in Whisparr. Reload the page.";

export const INSTANCE_DID_NOT_REPORT_THE_CHANGE =
  "Whisparr accepted the change but does not show it yet. Reload the page.";

export const WHISPARR_REFUSED_THE_READ =
  "Whisparr refused the request. The reason is in Whisparr's System → Log Files.";

export const INSTANCE_ANSWER_WAS_TOO_LARGE_TO_READ =
  "Whisparr's answer is too large for Cove to read.";

export const WHISPARR_LOGO_NAME = "Whisparr";

/** Each stage of Whisparr's queue, in Whisparr's own words and this product's sentence case. */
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

/** What confirms a search, read back off the instance by the command's own id. */
export const SCENE_SEARCH_IS_WITH_WHISPARR = "Whisparr is searching for this scene.";

/** The same press where Whisparr took the command and the read of it did not name it back. */
export const SCENE_SEARCH_NOT_CONFIRMED =
  "Whisparr accepted the search, but Cove could not confirm it.";

export const ALL_SCENES_DETAIL = "New and older scenes can download.";

/** Names no outcome, because the run is still going. */
export const WORKING_IN_WHISPARR = "Working";

/**
 * Whisparr's own word for a scene it has the file for. Drawn beside a state, never instead of one.
 */
export const MARKER_DOWNLOADED = "Downloaded";

// A video is a scene in Whisparr.
export const nounOfCard = (kind: LibraryCardKind) => (kind === "video" ? "scene" : kind);

/** The marker for an entity the instance could not be told which one it is, so was never asked. */
export const MARKER_NOT_LINKED = "No usable ID";

export const OPENS_IN_A_NEW_TAB = "(opens in a new tab)";

export const OPEN_IN_WHISPARR = "Open in Whisparr";

/** A control's name while it is unavailable: the name first, then the reason. */
export function nameWithReason(name: string, reason: string): string {
  return name.endsWith("…") ? `${name} ${reason}` : `${name}. ${reason}`;
}

/** `n` with a separator every three digits, in one locale so that a number reads the same everywhere. */
export function groupThousands(n: number): string {
  return n.toLocaleString("en-US");
}

/** The name the selection panel announces. Its visible header is the product's name alone. */
export function selectionPanelName(n: number): string {
  return `Whisparr, ${String(n)} selected`;
}

/** A count and what it counts, such as "12 scenes". The noun's plural only adds an "s". */
export function counted(count: number, noun: string): string {
  return `${groupThousands(count)} ${noun}${count === 1 ? "" : "s"}`;
}

// One entity's own page shows whether Whisparr has it, and a selection does not.
function addsTheMissingOnes(count: number, kind: WhisparrEntityKind): string[] {
  return count === 1 ? [] : [`Whisparr adds the ${kind}s it does not have.`];
}

/**
 * Only a studio has a narrower scope to go back to, so only a studio's confirmation says that going
 * back does not undo it.
 */
export function allScenesConfirmation(count: number, kind: WhisparrEntityKind): string {
  return [
    ...addsTheMissingOnes(count, kind),
    "New and older scenes that you do not have download when your indexers offer them. Scenes on Whisparr's exclusion list stay excluded.",
    ...(kind === "studio" ? [`${SCOPE_FUTURE_SCENES} does not stop the older ones.`] : []),
  ].join(" ");
}

export function newReleasesConfirmation(count: number): string {
  return [
    ...addsTheMissingOnes(count, "studio"),
    `New scenes download when your indexers offer them. Older scenes that Whisparr does not have go on its exclusion list, and ${SCOPE_ALL_SCENES} does not remove them. Older scenes that it already monitors can still download.`,
  ].join(" ");
}

export const READ_IS_STALE = "Cove could not read this again. These are the last values it read.";

export const LOADING = "Loading…";

/** A key Whisparr turned down, stated beside the key field, whose helper says where the key is. */
export const KEY_REFUSED = "Whisparr refused the API key.";

/** The same, said on a page that is not the settings page. */
export const KEY_REFUSED_ELSEWHERE = `${KEY_REFUSED} Copy the key from Whisparr's Settings → General into ${SETTINGS_PATH}.`;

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

export const SETUP_IS_BEING_CHECKED = "Checking the Whisparr Sync setup";

/** The checks did not answer, said off the settings page, where no Check again control is. */
export const SETUP_COULD_NOT_BE_READ_ELSEWHERE =
  "Cove could not check the Whisparr Sync setup. Reload the page.";

export const SETUP_NEEDS_VIDEOS_VIEW =
  "Your Cove account cannot read the Whisparr Sync setup. It needs the Videos view permission.";

/** Every route that changes Whisparr requires `extensions.configure`, whatever the setup. */
export const CHANGE_NEEDS_CONFIGURE_PERMISSION =
  "Your Cove account cannot change Whisparr. It needs permission to configure extensions.";

/**
 * Why a control that changes Whisparr is unavailable while a setup check fails.
 *
 * @param kind the first check that failed, or undefined where the answer named none
 * @param reason why that check failed, or null where the answer named none
 */
export function setupIncompleteReason(
  kind: SetupCheckKind | undefined,
  reason: SetupFailureReason | null,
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

/** Why the server refused a run: a setup check failed when it was asked. In the server's order. */
export const SETUP_INCOMPLETE_REFUSED = `Nothing was changed. Whisparr Sync setup is not finished. Finish the setup in ${SETTINGS_PATH}.`;

export const PRESS_WAS_REFUSED = {
  setup: SETUP_INCOMPLETE_REFUSED,
  unreachable: `Nothing was changed. ${COULD_NOT_REACH_WHISPARR}`,
  permission: CHANGE_NEEDS_CONFIGURE_PERMISSION,
};
