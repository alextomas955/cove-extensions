/** The product's specified sentences. */
import type {
  LibraryCardKind,
  MetadataSource,
  SceneDownload,
  SceneDownloadStage,
  SetupCheckKind,
  SetupCheckState,
  SetupFailureReason,
  WhisparrEntityKind,
} from "../../wire";

/** The library toolbar control's own name while the card badges are hidden. */
export const SHOW_WHISPARR_STATUS = "Show Whisparr status";

/** The same control's name once the badges are on. */
export const HIDE_WHISPARR_STATUS = "Hide Whisparr status";

/** The row of counts under a list toolbar, named for what it counts. */
export const WHISPARR_STATUS_ROW = "Whisparr";

/** What the row's counts are over, stated on the row itself. */
export const LIBRARY_COUNTS_ARE_FOR_THIS_PAGE =
  "These counts are for the cards on this page, not for the whole library.";

/** The row while its cards are still being read. */
export const CHECKING_WHISPARR = "Checking Whisparr…";

/**
 * Said beside the counts while cards are still being read, because a page is answered a batch at a
 * time and a running subtotal reads exactly like a finished one.
 */
export const STILL_COUNTING = "still counting";

/** Nothing could be reached, said once for the page on the control that asked. */
export const WHISPARR_STATUS_COULD_NOT_BE_READ =
  "Couldn't reach Whisparr, so no card can show a status.";

/** Nothing is connected, so nothing was asked, said once for the page on the control that asked. */
export const NO_WHISPARR_CONNECTED = "No Whisparr is connected, so no card can show a status.";

/** The status request itself never answered, said once for the page on the control that made it. */
export const THE_STATUS_READ_DID_NOT_COMPLETE =
  "The status check didn't finish, so no card can show a status.";

/** The badges are on where the display mode draws none, said on the control that turned them on. */
export const NO_PLACE_FOR_A_CARD_STATUS_HERE =
  "This display mode has no place for a per-card status. Switch to the Grid display mode to see it.";

/**
 * The name every menu row carries, which is not the name the scene tab's control of the same verb
 * carries.
 */
export const MENU_ADD = "Add";

/** Sits beside {@link MENU_UNMONITOR}, so the pair reads as one axis at a glance. */
export const MENU_MONITOR = "Monitor";

export const MENU_UNMONITOR = "Unmonitor";

/** What unmonitoring a studio or performer leaves in place, stated where it is chosen. */
export const UNMONITOR_KEEPS_MONITORED_SCENES =
  "Whisparr stops adding new scenes. The scenes it already monitors stay monitored and can still download.";

export const MENU_EXCLUDE = "Exclude";

/** The undo of {@link MENU_EXCLUDE}. */
export const MENU_REMOVE_EXCLUSION = "Remove exclusion";

/** The scene tab's monitor control, while the instance is not monitoring the scene. */
export const MONITOR_IN_WHISPARR = "Monitor in Whisparr";

/** The entity control's own name before its monitored state has been read. */
export const WHISPARR_UNREAD = "Whisparr";

/** The entity control's own name while the entity is not monitored in Whisparr. */
export const WHISPARR_NOT_MONITORED = "Whisparr, not monitored";

/** The same control's name while Whisparr has the entity and does not monitor it. */
export const WHISPARR_IN_WHISPARR_NOT_MONITORED = "Whisparr, in Whisparr, not monitored";

/** The same control's name once the connected instance monitors the entity. */
export const WHISPARR_MONITORED = "Whisparr, monitored";

/** The same control's name when the read answered a refusal, which states no monitored state. */
export const WHISPARR_STATUS_UNKNOWN = "Whisparr, status unknown";

/** The entity's monitored state could not be read. */
export const MONITORING_COULD_NOT_BE_READ = "Couldn't read this from Whisparr.";

/** An action that never reached the instance. */
export const ACTION_DID_NOT_REACH_WHISPARR =
  "Cove could not carry that out. Nothing here was changed; try again shortly.";

/** A background run the last action started, while it is still going. */
export const RUN_STARTED = "Started. Its progress is in Cove's job list.";

/** A run that completed and reported no result line of its own. */
export const RUN_FINISHED = "Finished. Cove's job list has the result.";

/** A run that failed or was cancelled. */
export const RUN_DID_NOT_FINISH = "The run stopped before it finished. Cove's job list says why.";

/** The monitor verb at the narrower scope. */
export const SCOPE_FUTURE_SCENES = "Monitor new releases";

/** What the narrower scope does to the older scenes, stated where the scope is chosen. */
export const NEW_RELEASES_ONLY_EXCLUDES_OLDER_SCENES =
  "Whisparr excludes every scene released before now. Choosing Monitor all scenes later does not bring them back.";

/** The monitor verb at the wider scope, named for what it does with what Whisparr already lists. */
export const SCOPE_ALL_SCENES = "Monitor all scenes";

/** What the wider scope costs, stated where the scope is chosen rather than after it is taken. */
export const ALL_SCENES_ADDS_THE_BACK_CATALOGUE =
  "Whisparr monitors every scene it lists that you do not own, and adds older scenes it has not excluded. A monitored scene downloads when your indexers offer it, so this uses indexer traffic and disk. Older scenes rarely appear in your indexers' RSS feeds, so use Search all monitored to look for them.";

/** That the wider scope is a one-way door, stated where the scope is chosen. */
export const ALL_SCENES_IS_NOT_UNDONE_BY_A_LATER_SCOPE_CHANGE =
  "Choosing Monitor new releases later does not undo this: a scene already monitored stays monitored.";

/** What the search costs, stated where it is chosen rather than after it is taken. */
export const SEARCH_ALL_MONITORED_SPENDS_TRAFFIC_AND_DISK =
  "Whisparr searches for every scene it monitors for the selection and downloads what it finds. That uses indexer traffic and disk.";

/** The same scene tab control once the instance monitors the scene, in Whisparr's own word. */
export const UNMONITOR_IN_WHISPARR = "Unmonitor in Whisparr";

/**
 * Why a selection larger than the bound did nothing.
 *
 * @param bound the count the route refused above, read off its own refusal
 */
export function bulkSelectionIsOverTheBoundSentence(bound: number): string {
  return `Cove acts on at most ${String(bound)} entities in one run, and you selected more. Nothing was changed; select fewer and repeat over the rest.`;
}

/** Any other refusal of the whole gesture. */
export const RUN_WAS_NOT_STARTED =
  "Cove could not start this run. Nothing was changed; try again shortly.";

/** The overlay's way out, on the choice it presents. */
export const BULK_CANCEL = "Cancel";

/** The overlay's way out when there is nothing to choose between. */
export const BULK_CLOSE = "Close";

/** The three secondary actions, named as the product names them everywhere it offers them. */
/** Re-checks the catalogue against the provider and the connected instance. */
export const ACTION_REFRESH = "Refresh";

export const ACTION_ADD_ALL_MISSING = "Add all missing";
export const ACTION_REFLECT_OWNED = "Reflect owned";
export const ACTION_SEARCH_ALL_MONITORED = "Search all monitored";

/** Why a control is unavailable while the last thing asked for is still on its way. */
export const WAITING_FOR_WHISPARR = "Waiting for Whisparr to answer the last thing you asked for.";

/** Where the settings page sits in Cove's menus. A sentence outside that page draws it as a link. */
export const SETTINGS_PATH = "Settings → Extensions → Whisparr Sync";

/** Nothing is connected, said on a page that is not the settings page. */
export const NO_INSTANCE_CONNECTED = `No Whisparr instance is connected. Connect one under ${SETTINGS_PATH}.`;

/**
 * The account that asked holds no read over the entity, so nothing was sent for it.
 *
 * @param noun what the entity is, in the singular: studio or performer
 */
export function callerMayNotReach(noun: string): string {
  return `Your account can't see this ${noun}, so Cove left it alone.`;
}

/** Each metadata source as a reader knows it. */
export const SOURCE_NAME: Record<MetadataSource, string> = {
  stashDb: "StashDB",
  thePornDb: "ThePornDB",
};

/**
 * The entity has no link from the metadata source the connected instance identifies entities by.
 *
 * @param noun what the entity is, in the singular: scene, studio or performer
 * @param source the instance's source, or null where the answer named none
 */
export function noLinkFromTheInstanceSource(noun: string, source: MetadataSource | null): string {
  if (source === null) {
    return `Cove has no link for this ${noun} from the source your Whisparr uses. Link it to that source in Cove first.`;
  }
  const name = SOURCE_NAME[source];
  return `Cove has no ${name} link for this ${noun}, and your Whisparr finds ${noun}s only by ${name}. Link it to ${name} in Cove first.`;
}

/**
 * The entity carries several links the connected instance would read as the same source, naming
 * different entities.
 *
 * @param noun what the entity is, in the singular: scene, studio or performer
 * @param source the instance's source, or null where the answer named none
 */
export function severalLinksFromTheInstanceSource(
  noun: string,
  source: MetadataSource | null,
): string {
  const links =
    source === null
      ? "conflicting links from the source your Whisparr uses"
      : `more than one ${SOURCE_NAME[source]} link, naming different ${noun}s`;
  return `This ${noun} has ${links}. Keep the right one and remove the others, on its page in Cove.`;
}

/** The instance offers no quality profile, so nothing could be composed to send. */
export const INSTANCE_OFFERS_NO_QUALITY_PROFILE =
  "Whisparr has no quality profile. Add one there and try again.";

/** The instance offers no library root, so nothing could be composed to send. */
export const INSTANCE_OFFERS_NO_ROOT_FOLDER =
  "Whisparr has no root folder. Add one there and try again.";

/** The folder this entity's own files sit in has no agreed Whisparr spelling. */
export const NO_AGREED_ROOT_FOR_THIS_ENTITY = `Cove doesn't know where Whisparr keeps this folder. Enter its path under "Where Whisparr holds your folders" in ${SETTINGS_PATH}.`;

/** The instance was asked and no whole answer arrived. */
export const COULD_NOT_REACH_WHISPARR = "Couldn't reach Whisparr. Check that it is running.";

/** Reads again a status that did not arrive. */
export const TRY_AGAIN = "Try again";

/** The instance answered and declined. */
export const INSTANCE_REFUSED = "Whisparr would not do this. Nothing here was changed.";

/** The instance answered, and the answer was past what this extension reads at once. */
export const INSTANCE_ANSWER_WAS_TOO_LARGE_TO_READ =
  "Whisparr's answer was too large to read. Reload for its current state.";

/** The instance answered, and holds no such entry. */
export const INSTANCE_HOLDS_NO_SUCH_ENTRY =
  "Whisparr no longer holds this. Reload for its current state.";

/** The change was accepted, and the read taken straight after it does not report it. */
export const INSTANCE_DID_NOT_REPORT_THE_CHANGE =
  "Whisparr took the change but doesn't report it. Reload for its current state.";

/**
 * A search asked for on an entity Whisparr does not hold. A true statement, not a failure, so it
 * renders differently from a failed request.
 */
export const SEARCH_WITH_NO_ENTRY = "Add this to Whisparr and monitor it before searching.";

/** The scene tab's read did not reach the instance. The tab draws Try again beneath it. */
export const SCENE_COULD_NOT_REACH_WHISPARR = `Couldn't reach Whisparr to read this scene. Check that it is running, then select ${TRY_AGAIN}.`;

/** The product's own name, drawn beside the state chip in the scene tab's header. */
export const SCENE_HEADER_WHISPARR = "Whisparr";

/**
 * The accessible name of the product's mark, which carries no text of its own.
 *
 * Its own constant rather than one of the two above. Those name text the reader sees on other
 * surfaces, and an edit to either of them must not rename the mark with it.
 */
export const WHISPARR_LOGO_NAME = "Whisparr";

/** The label on the scene tab's quality row, which names the file the instance holds. */
export const SCENE_FACT_QUALITY = "Quality";

/** The label on the scene tab's profile row. */
export const SCENE_FACT_PROFILE = "Quality profile";

/** The label on the scene tab's cutoff row, which the profile above it resolves. */
export const SCENE_FACT_CUTOFF = "Cutoff";

/** The label on the scene tab's download row, which states where the scene is in Whisparr's queue. */
export const SCENE_FACT_DOWNLOAD = "Download";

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

/** The scene tab's add control. */
export const SCENE_ADD = "Add to Whisparr";

/** The scene tab's search control, named as both surfaces name it. */
export const SCENE_SEARCH = "Search now";

/** The excluding half of the tab's one exclusion control. */
export const SCENE_EXCLUDE = "Exclude from Whisparr";

/** The removing half of the same control, which is what the reader sees once it is excluded. */
export const SCENE_REMOVE_EXCLUSION = "Remove exclusion";

/** A search asked for on a scene the instance holds no entry for, on the scene's own tab. */
export const SCENE_SEARCH_NEEDS_AN_ENTRY = "Add this to Whisparr before searching for it.";

/** The monitor control's own no-entry sentence, which names monitoring rather than searching. */
export const SCENE_MONITOR_NEEDS_AN_ENTRY = "Add this to Whisparr before monitoring it.";

/** The add control's reason once the instance holds the scene. */
export const SCENE_IS_ALREADY_IN_WHISPARR = "Whisparr already holds this scene.";

/** Why the other three controls are unavailable on an excluded scene. */
export const SCENE_IS_ON_THE_EXCLUSION_LIST =
  "This scene is excluded in Whisparr, so Cove will not add, monitor or search for it. Remove the exclusion first.";

/** The scene tab's control that hands the file Cove holds to Whisparr's entry for the scene. */
export const SCENE_LINK_MY_FILE = "Link my file";

/** Why the scene tab offers Link my file, in Whisparr's word for an entry with no file. */
export const SCENE_FILE_NOT_IN_WHISPARR =
  "Whisparr lists this scene as missing, but Cove has its file. Whisparr downloads a missing scene it monitors when your indexers offer it. Link my file gives Whisparr the file Cove has.";

/** What confirms a search, read back off the instance by the command's own id. */
export const SCENE_SEARCH_IS_WITH_WHISPARR =
  "Whisparr is searching for this scene. What it downloads appears in Cove after the import.";

/**
 * Why a selection larger than the search row's own bound did nothing.
 *
 * @param bound the count the route refused above, read off its own refusal
 */
export function batchSearchIsOverTheBoundSentence(bound: number): string {
  return `A search runs against every indexer Whisparr has, so Cove searches at most ${String(bound)} scenes in one run, and you selected more. Nothing was sent; select fewer and repeat over the rest.`;
}

/** What a `{provider}` slot reads as before any page has answered. */
export const THE_METADATA_SOURCE = "your metadata source";

/** A missing-check whose provider did not answer. */
export const PROVIDER_UNREACHABLE =
  "Couldn't reach {provider} to check what's missing. Try again shortly.";

/** A missing-check that succeeded and found nothing missing. Only for a check that did succeed. */
export const NOTHING_MISSING = "You own every scene {provider} lists for {entity}.";

/** Nothing missing from a list Whisparr has stopped adding to short of the provider's count. */
export const NOTHING_WHISPARR_LISTS_IS_MISSING = "You own every scene Whisparr lists for {entity}.";

/** An empty list for an entity the provider counts no scenes for. */
export const SOURCE_LISTS_NO_SCENES =
  "{provider} lists no scenes for {entity}. The {provider} link on {entity} may be wrong.";

/** An empty list while Whisparr still lists fewer scenes than the provider counts. */
export const SCENES_STILL_ARRIVING =
  "Whisparr is still adding the scenes {provider} lists for {entity}. Refresh in a while.";

/**
 * An empty list for an entity Whisparr holds and never read the scene list of. The line under the bar
 * states the two counts and carries the control that asks for the rest.
 */
export const FULL_LIST_NOT_READ =
  "Whisparr has not read in every scene {provider} lists for {entity}, so this tab can't say what you are missing.";

/** An empty list for an entity Whisparr follows for new releases only. */
export const ONLY_NEW_RELEASES_FOLLOWED =
  "Whisparr follows only new releases for {entity}, so it excludes the older scenes {provider} lists. To get them, select the Whisparr button beside Edit and select Monitor all scenes. Then, in Whisparr, remove those scenes under Settings → Import Lists → Import List Exclusions, and select Refresh & Scan on the studio's page.";

/** Cove names no metadata source, so there is nothing to read a catalogue from. */
export const NO_METADATA_PROVIDER_CONFIGURED =
  "Set up a {provider} source under Settings → Data Sources & Data → Metadata Servers.";

/** The entity carries no identifier the provider issued, and its name matched nothing exactly. */
export const NO_PROVIDER_ID_FOR_ENTITY =
  "No {provider} id for {entity}. Identify it in Cove first.";

/**
 * Whisparr holds no entry for the entity, so it lists no scenes under it. The surface offers the
 * add that makes the list exist.
 */
export const ENTITY_NOT_IN_WHISPARR =
  "Whisparr does not have {entity} yet, so it lists no scenes to compare against your library.";

/** What the add offered beside that sentence does, stated before it is pressed. */
export const ADD_TO_WHISPARR_TRACKS_ONLY =
  "Whisparr will then list every scene it knows of. Nothing is monitored or downloaded until you say so.";

/** What heads the panel of ways the entity can be added. */
export const ADD_TO_WHISPARR = "Add to Whisparr";

/** The control that opens that panel. The trailing dots say nothing is sent on the press. */
export const ADD_TO_WHISPARR_CHOOSE = "Add to Whisparr...";

/** The row that adds the entity for its catalogue alone, named beside the two monitor scopes. */
export const ADD_TO_WHISPARR_WITHOUT_MONITORING = "Add without monitoring";

/** The same control while the add is in flight. */
export const ADDING_TO_WHISPARR = "Adding...";

/** The instance was asked for the entity's scenes and nothing whole arrived. */
export const WHISPARR_CATALOGUE_NOT_READ =
  "Couldn't read what Whisparr lists for {entity}. Try again shortly.";

/**
 * The instance was asked which scenes it excludes and nothing whole arrived, so the list below
 * carries the scenes this reader excluded as well as the ones missing.
 */
export const WHISPARR_EXCLUSIONS_NOT_READ =
  "Couldn't read what you've excluded in Whisparr, so this list may include scenes you excluded. " +
  "Try again shortly.";

/** The instance declares no profile or no root, so no add could be composed. */
export const WHISPARR_HOLDS_NO_ADD_DEFAULTS =
  "Whisparr has no quality profile or library root. Set both in Whisparr first.";

/** The add was sent and did not take, said on the control that sent it. */
export const ADD_TO_WHISPARR_DID_NOT_TAKE =
  "Whisparr did not add {entity}. Nothing was changed; try again shortly.";

/** A title search over the whole catalogue that matched nothing. Renders with a way to clear it. */
export const NO_TITLES_MATCH = "No titles match that search.";

/** A filtered catalogue that matched nothing. */
export const NO_SCENES_MATCH_THESE_FILTERS =
  "No scenes match these filters. Clear them to see the whole catalogue.";

/**
 * What a surface says while a run this browser started is still working through something.
 *
 * Names no outcome: the run is still going, and what the instance ends up holding is read when it
 * stops.
 */
export const WORKING_IN_WHISPARR = "Working";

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

/**
 * The marker saying the instance holds a file, which is drawn beside a state and never instead.
 * Whisparr's own word for a scene it has the file for.
 */
export const MARKER_DOWNLOADED = "Downloaded";

/** The marker for an entity the instance could not be told which one it is, so was never asked. */
export const MARKER_NOT_LINKED = "Not linked";

/**
 * Why a card was never asked about, for the chip's title and the count of such cards. A page read
 * does not say which of the two causes a card has, so the sentence names both.
 *
 * @param kind which kind of card the page holds
 * @param source the source the page was read in, or null where the answer named none
 */
export function notLinkedReason(kind: LibraryCardKind, source: MetadataSource | null): string {
  if (source === null) {
    return "No usable link in Cove from the source your Whisparr uses: none, or several that disagree. Whisparr was never asked. Fix the link in Cove first.";
  }
  const name = SOURCE_NAME[source];
  const noun = kind === "video" ? "scene" : kind;
  return `No usable ${name} link in Cove: none, or several that disagree. Your Whisparr finds ${noun}s only by ${name}, so it was never asked. Fix the link in Cove first.`;
}

/** The catalogue tab's own name, drawn at the left of its toolbar. */
export const MISSING_TAB_HEADING = "Missing";

/** The name of the card control that ticks one scene, which carries no text of its own. */
export const MISSING_SELECT_SCENE = "Select scene";

/** The same control once the scene is ticked. */
export const MISSING_DESELECT_SCENE = "Deselect scene";

/** The control the empty state offers that puts the whole catalogue back. */
export const MISSING_CLEAR_FILTERS = "Clear filters";

/** The control it offers beside that one, which drops the title search alone. */
export const MISSING_CLEAR_SEARCH = "Clear search";

/** The accessible name of the page control under the grid, which announces what it pages. */
export const MISSING_PAGES = "Missing scenes pages";

/** The placeholder in the toolbar's title search. */
export const MISSING_SEARCH_PLACEHOLDER = "Search titles";

/** The ordering menu's own name. */
export const MISSING_SORT_MENU = "Sort";

/** The control that marks everything the source lists for the entity. */
export const MISSING_MONITOR_ALL = "Monitor all";

/** The control beside it that stops Whisparr wanting everything the list holds. */
export const MISSING_UNMONITOR_ALL = "Unmonitor all";

/** The selection bar's three gestures, worded as Cove's own list selection bar words them. */
export const SELECT_ALL = "Select all";

/** @see SELECT_ALL */
export const DESELECT_ALL = "Deselect all";

/** @see SELECT_ALL */
export const INVERT_SELECTION = "Invert";

/**
 * The two verbs the selection bar offers over the ticked scenes.
 *
 * Declared apart from the menu rows of the same verb, so renaming a row leaves the bar alone.
 */
export const SELECTION_MONITOR = "Monitor";

/** @see SELECTION_MONITOR */
export const SELECTION_UNMONITOR = "Unmonitor";

/** The selection bar's one verb that downloads, so it is confirmed first. */
export const SELECTION_SEARCH = "Search";

/**
 * What a card's footer counts, or null where it counts nothing.
 *
 * A half that counts nothing is left out rather than rendered as a zero, which would read as a
 * measurement of the scene.
 */
export function cardCountsLine(performerCount: number, tagCount: number): string | null {
  const parts: string[] = [];
  if (performerCount > 0) {
    parts.push(`${String(performerCount)} ${performerCount === 1 ? "performer" : "performers"}`);
  }
  if (tagCount > 0) {
    parts.push(`${String(tagCount)} ${tagCount === 1 ? "tag" : "tags"}`);
  }
  return parts.length === 0 ? null : parts.join(" · ");
}

/** The name of the card control that monitors one scene. */
export function monitorSceneName(title: string): string {
  return `Monitor ${title} in Whisparr`;
}

/** The name of the card control that stops Whisparr monitoring one scene. */
export function unmonitorSceneName(title: string): string {
  return `Unmonitor ${title} in Whisparr`;
}

/**
 * The visible labels on a card's controls. Each control's accessible name starts with its label and
 * adds the scene's title, so two cards' controls are told apart.
 */
export const CARD_MONITOR = "Monitor";

/** @see CARD_MONITOR */
export const CARD_UNMONITOR = "Unmonitor";

/** @see CARD_MONITOR */
export const CARD_SEARCH = "Search";

/** The name of the card control that asks Whisparr to look for one scene, under the same rule. */
export function searchSceneName(title: string): string {
  return `Search Whisparr for ${title}`;
}

/** The name of the card link that opens one scene where its source shows it. */
export function openSceneName(title: string): string {
  return `Open ${title} at your metadata source`;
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

/** What a facet control reads while nothing is picked in it. */
export function facetCoversEverything(menuLabel: string): string {
  return `All ${menuLabel.toLowerCase()}`;
}

/** The range a page covers, out of the whole catalogue. */
export function countLine(from: number, to: number, total: number, atCeiling: boolean): string {
  return `${String(from)}–${String(to)} of ${String(total)}${atCeiling ? "+" : ""}`;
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
 * What the tab states while Whisparr is still building the entity's catalogue.
 *
 * "about" is load-bearing: the second figure is the metadata source's own count of the catalogue,
 * not a promise about how many scenes Whisparr will end with.
 *
 * @param listed how many scenes Whisparr lists for the entity
 * @param counted how many the metadata source counts in the same catalogue
 */
export function catalogueStillArriving(listed: number, counted: number): string {
  return `Whisparr has ${groupThousands(listed)} of about ${groupThousands(counted)} so far.`;
}

/**
 * What the tab states for an entity Whisparr holds and never read the scene list of, beside the
 * control that asks for the rest.
 *
 * @param listed how many scenes Whisparr lists for the entity
 * @param counted how many the metadata source counts in the same catalogue
 */
export function catalogueNeverRead(listed: number, counted: number): string {
  return `Whisparr lists ${groupThousands(listed)} of about ${groupThousands(counted)}, because it was never asked for the rest. Listing them monitors and downloads nothing.`;
}

/** Asks Whisparr to read in the entity's whole scene list. */
export const LIST_EVERY_SCENE = "List every scene";

/** The same control while the request is in flight. */
export const ASKING_FOR_EVERY_SCENE = "Asking...";

/** The request did not take, said beside the control that sent it. */
export const LIST_EVERY_SCENE_DID_NOT_TAKE =
  "Whisparr did not take the request. Try again shortly.";

/**
 * What the tab states once Whisparr has stopped adding scenes short of the source's count.
 *
 * @param listed how many scenes Whisparr lists for the entity
 * @param counted how many the metadata source counts in the same catalogue
 */
export function catalogueStoppedShort(listed: number, counted: number): string {
  return `Whisparr lists ${groupThousands(listed)} of about ${groupThousands(counted)}. Scenes on its Import List Exclusions are not listed.`;
}

/** How many scenes are ticked. */
export function selectionCount(n: number): string {
  return n === 1 ? "1 selected" : `${String(n)} selected`;
}

/** What heads the selection popover, and the name the panel announces. */
export function selectionMenuHeader(n: number): string {
  return `Whisparr · ${selectionCount(n)}`;
}

/** How many entities a choice covers, or nothing where it covers one. */
function entitiesCovered(n: number, kind: WhisparrEntityKind | "scene"): string[] {
  return n === 1 ? [] : [`This covers ${String(n)} ${kind}s.`];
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
    ...entitiesCovered(count, kind),
    ALL_SCENES_ADDS_THE_BACK_CATALOGUE,
    ...(kind === "studio" ? [ALL_SCENES_IS_NOT_UNDONE_BY_A_LATER_SCOPE_CHANGE] : []),
  ].join(" ");
}

/** What marking a catalogue costs, stated where the whole catalogue is about to be marked. */
export const MONITORING_STARTS_NO_SEARCH =
  "Monitoring starts no search now. Whisparr downloads a monitored scene when your indexers offer it.";

/**
 * What the confirmation in front of the whole catalogue states.
 *
 * @param count how many scenes the list holds, across every page, without the owned and excluded
 *   ones, narrowed by the search and the filters in force
 */
export function monitorAllConfirmation(count: number): string {
  const covered =
    count === 1
      ? "This monitors the 1 scene in this list."
      : `This monitors all ${String(count)} scenes in this list, across every page.`;

  return `${covered} The scenes you already have and the ones you excluded in Whisparr are not in the list. ${MONITORING_STARTS_NO_SEARCH}`;
}

/**
 * What the confirmation in front of unmonitoring the whole list states.
 *
 * @param count how many scenes the list holds, across every page, narrowed by the search and the
 *   filters in force
 */
export function unmonitorAllConfirmation(count: number): string {
  const covered =
    count === 1
      ? "This unmonitors the 1 scene in this list."
      : `This unmonitors all ${String(count)} scenes in this list, across every page.`;

  return `${covered} Whisparr stops looking for them. They stay in Whisparr, and nothing is deleted.`;
}

/** Why the whole-catalogue control is unavailable: the list it would mark is empty. */
export const MONITOR_ALL_HAS_NOTHING_TO_MARK = "This list has no scenes to mark.";

/**
 * What the confirmation in front of the search states.
 *
 * @param count how many entities the choice covers
 * @param kind the kind of entity the choice covers
 */
export function searchAllMonitoredConfirmation(count: number, kind: WhisparrEntityKind): string {
  return [...entitiesCovered(count, kind), SEARCH_ALL_MONITORED_SPENDS_TRAFFIC_AND_DISK].join(" ");
}

/**
 * What the confirmation in front of a selection's narrower scope states. The selection can hold
 * studios Whisparr does not have yet, and monitoring one adds it and links the files you own.
 *
 * @param count how many studios the choice covers
 */
export function newReleasesConfirmation(count: number): string {
  return [
    ...entitiesCovered(count, "studio"),
    "Whisparr adds any of these studios it does not have yet, and Cove links the files you own to them.",
    NEW_RELEASES_ONLY_EXCLUDES_OLDER_SCENES,
  ].join(" ");
}

/** What the confirmation in front of a video selection's search states. */
export function sceneSearchConfirmation(count: number): string {
  return [
    ...entitiesCovered(count, "scene"),
    "Whisparr searches for each selected scene it monitors and downloads what it finds. That uses indexer traffic and disk.",
  ].join(" ");
}

/** What the confirmation in front of a Missing-tab selection's search states. */
export function missingSearchConfirmation(count: number): string {
  return [
    ...entitiesCovered(count, "scene"),
    "Whisparr searches every indexer for each selected scene it has an entry for and downloads what it finds. That uses indexer traffic and disk.",
  ].join(" ");
}

/** What the confirmation in front of a video selection's exclusion states. */
export function sceneExcludeConfirmation(count: number): string {
  return [
    ...entitiesCovered(count, "scene"),
    `Whisparr will not add an excluded scene again, even for a studio or performer it monitors. To undo it, select the scenes again and choose ${MENU_REMOVE_EXCLUSION}.`,
  ].join(" ");
}

/** A refresh that failed over content already on screen. */
export const READ_IS_STALE =
  "Cove couldn't check this just now. These are the last values it read.";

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
 * What is wrong and what to change, for each reason a setup check fails or warns. Total by type, so
 * a reason added to the wire enum fails this build. Stated on the settings page, so a sentence can
 * name a section of it.
 */
export const SETUP_FAILURE: Record<SetupFailureReason, string> = {
  notConfigured: "No Whisparr address or API key is saved. Enter both and save.",
  unreachable:
    "Cove can't reach Whisparr at the saved address. Check the address and that Whisparr is running.",
  keyRejected:
    "Whisparr rejects the saved API key. Copy the key from Whisparr's General settings and save it here.",
  notWhisparr:
    "The saved address does not answer as Whisparr. Check the address, including any URL base.",
  versionNotManaged:
    "The saved address answers as an app other than Whisparr v5. Whisparr Sync works only with Whisparr v5. Whisparr v5 has no release channel yet, so use a develop build.",
  sourceUnread: `Cove can't read Whisparr's metadata source. Finish Whisparr's first-time setup and choose ${SOURCE_NAME.stashDb} or ${SOURCE_NAME.thePornDb}. Then press "Check again".`,
  rootsUnreadable:
    "Cove can't read Whisparr's root folders. Make sure Whisparr is running, then press \"Check again\".",
  noRootFolders:
    'Whisparr has no root folder. Add one in Whisparr\'s Media Management settings. Then press "Check again".',
  rootNotInCoveLibrary:
    'No Cove library path holds this Whisparr root folder. Add the folder as a library path in Cove under Settings → Library → Paths & Storage, or remove the root folder in Whisparr. Then press "Check again".',
  renamingOn:
    'Whisparr renames the files it imports. In Whisparr\'s Media Management settings, turn off "Rename Scenes" and "Rename Movies". Then press "Check again".',
  renamingUnreadable:
    "Cove can't read Whisparr's renaming settings. Make sure Whisparr is running, then press \"Check again\".",
  hardLinksOff:
    'Whisparr copies the files it imports. Turn on "Use Hardlinks instead of Copy" in Whisparr\'s Media Management settings. Then press "Check again".',
  hardLinksUnreadable:
    "Cove can't read Whisparr's hard-link setting. Make sure Whisparr is running, then press \"Check again\".",
  notWritable:
    'Cove can\'t make a folder or write a file in this library path. Give the account Cove runs as write access to it. Then press "Check again".',
  linkRefused:
    'The drive under this library path does not allow hard links. Keep the library on a drive that does. Then press "Check again".',
  notRegistered: 'Whisparr does not have the import webhook. Press "Register in Whisparr" below.',
  registrationUnreadable:
    "Cove can't read Whisparr's list of connections. Make sure Whisparr is running, then press \"Check again\".",
  noMetadataServer:
    'Cove has no metadata server for the metadata source Whisparr uses. Without one, the scenes Whisparr imports reach Cove without their details. Add the server and its API key under Settings → Data Sources & Data → Metadata Servers. Then press "Check again".',
  monitorNewItemsOff:
    'Whisparr\'s "Monitor New Items" setting is off. Whisparr adds the new scenes it finds for a studio or performer you monitor, but does not monitor them, so it does not download them. In Whisparr, go to Settings → General and turn on "Monitor New Items". Then press "Check again".',
  monitorNewItemsUnreadable:
    'Cove can\'t read Whisparr\'s "Monitor New Items" setting. Make sure Whisparr is running, then press "Check again".',
};

/**
 * A root folder that matched no library path, where a library path's own reading says why. The
 * folder section lists that library path, so a stated path can settle it.
 */
export const SETUP_ROOT_NEEDS_A_STATED_PATH =
  "Cove can't work out the path Whisparr uses for the library folder that holds this root folder. Enter it below.";

/**
 * A root folder that matched no library path while a library path held no scanned video, so Cove
 * could not ask Whisparr about that path. It replaces the root folder sentence: a stated path is
 * refused for the same reason.
 */
export const SETUP_ROOT_AWAITS_A_SCANNED_VIDEO =
  'No Cove library path matches this Whisparr root folder yet. Cove can check a library folder only once it holds a scanned video. If this root is one of Cove\'s library folders, put one video in it and scan the library. Then press "Check again".';

/** What the setup card marks a listed check with. It lists no other state. */
export const SETUP_STATE_LABEL = { failed: "Failed", warning: "Warning" } satisfies Partial<
  Record<SetupCheckState, string>
>;

/** How many checks did not run because an earlier one failed. */
export function setupChecksNotRunSentence(count: number): string {
  return count === 1
    ? "1 check did not run, because an earlier check failed."
    : `${String(count)} checks did not run, because an earlier check failed.`;
}

/** The disclosure holding the checks that passed. */
export function setupPassedChecks(count: number): string {
  return count === 1 ? "1 check passed" : `${String(count)} checks passed`;
}

/** Heads the setup card before the checks have answered. */
export const SETUP_TITLE = "Setup checks";

/** Heads the setup card while a check fails. */
export function setupChecksFailedTitle(count: number): string {
  return count === 1 ? "1 setup check failed" : `${String(count)} setup checks failed`;
}

/** What a failed check stops, stated under that heading. */
export const SETUP_NOTHING_CHANGES_YET =
  "Cove changes nothing in Whisparr until every check passes. A warning does not stop Cove.";

/** The control that runs every check again. */
export const SETUP_CHECK_AGAIN = "Check again";

/** Heads the setup card once no check fails. */
export const SETUP_READY = "Whisparr Sync is set up";

/** The checks have not answered yet. */
export const SETUP_IS_BEING_CHECKED = "Cove is checking the Whisparr Sync setup.";

/** The checks did not answer. */
export const SETUP_COULD_NOT_BE_READ =
  "Cove couldn't check the Whisparr Sync setup. Try again shortly.";

/** The checks ran again, and that run did not answer. */
export const SETUP_CHECK_AGAIN_FAILED =
  "Cove couldn't run the checks again. This is the last result.";

/**
 * Why a control that changes Whisparr is unavailable while a setup check fails.
 *
 * @param kind the first check that failed, or undefined where the answer named none
 */
export function setupIncompleteReason(kind: SetupCheckKind | undefined): string {
  const failed = kind === undefined ? "" : ` This check failed: ${SETUP_CHECK_NAME[kind]}.`;
  return `Whisparr Sync is not set up.${failed} ${SETTINGS_PATH} says what to change.`;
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

/** Why the server refused a run: a setup check failed when it was asked. */
export const SETUP_INCOMPLETE_REFUSED = `Whisparr Sync is not set up, so nothing was sent to Whisparr. ${SETTINGS_PATH} says what to change.`;
