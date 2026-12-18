/** The settings page's specified sentences. */
import type { MetadataSource, UpgradeBehavior } from "../wire";
// The e2e specs load this module under Node, which resolves only an explicit extension.
import { SOURCE_NAME, groupThousands } from "../common/ui/copy.ts";

/** "a", "a and b", "a, b and c". */
function listWithAnd(items: readonly string[]): string {
  return items.length === 1 ? items[0] : `${items.slice(0, -1).join(", ")} and ${items.at(-1)}`;
}

/** Heads the lines of files Whisparr imported that Cove did not take in. */
export const IMPORT_BLOCK_HEADING = "Some files Whisparr imported are not in your Cove library";

/** Clears every listed file and the passed-over count. Nothing is imported or tried again. */
export const IMPORT_DISMISS = "Dismiss all";

/** Runs the import again for one listed file. */
export const IMPORT_TRY_AGAIN = "Try again";

/** The import ran again for this file and refused it again. The cause line above says why. */
export const IMPORT_TRIED_AGAIN_REFUSED = "Cove tried again and still could not take this file in.";

/** The import ran again and was held: Cove has no metadata server for Whisparr's source. */
export const IMPORT_TRIED_AGAIN_HELD =
  "On hold until Cove has a metadata server. Cove takes the file in once you add one.";

/** The read behind the block failed, so whether any import was refused is not known. */
export const IMPORT_REPORT_UNREADABLE =
  "Cove could not read what happened to the files Whisparr imported.";

/** No Cove library folder holds the reported file at all. */
export const IMPORT_CAUSE_NOT_FOUND = "No Cove library folder holds this file.";

/** The reported name is under more than one library folder, so none was chosen. */
export const IMPORT_CAUSE_AMBIGUOUS =
  "This name is under more than one of your library folders, so Cove did not choose between them.";

/** The file was found where it was reported and Cove's own import would not take it. */
export const IMPORT_CAUSE_UNREADABLE = "Cove found this file and would not take it in.";

/** A download that landed in the folders Cove keeps for Whisparr and could not be moved on. */
export const IMPORT_CAUSE_NOT_PLACED =
  "Cove couldn't place this file in your library, so it stayed where Whisparr put it.";

/** The reported path is under none of the root folders Whisparr declares. */
export const IMPORT_CAUSE_OUTSIDE_ROOT_FOLDERS =
  "Whisparr reported this file outside all of its root folders.";

/** Whisparr could not be asked for its root folders, or has none. */
export const IMPORT_CAUSE_NO_ROOT_FOLDERS =
  "Cove could not read any root folder from Whisparr when this file arrived.";

/** Cove had no library folder to look in. */
export const IMPORT_CAUSE_NO_LIBRARY_FOLDERS =
  "Cove had no library folder to look in when this file arrived.";

/** Cove's own import could not be reached. */
export const IMPORT_CAUSE_IMPORT_UNAVAILABLE =
  "Cove's import was not available when this file arrived.";

/** Two or more Cove scenes carry the identifier the delivery named. */
export const IMPORT_CAUSE_AMBIGUOUS_IDENTITY =
  "More than one Cove scene has this scene's ID, so Cove did not choose between them.";

/** Cove holds the file with no scene, and no Cove scene carries an identifier the delivery named. */
export const IMPORT_CAUSE_HELD_WITHOUT_SCENE =
  "Cove could not tell which scene this file belongs to, so it did not take it in.";

/** One Whisparr root folder's outstanding refusals. */
export function importRefusalsUnderRootSentence(root: string, count: number): string {
  return `${String(count)} ${count === 1 ? "file" : "files"} under ${root} ${count === 1 ? "has" : "have"} not reached your library since an import from it last worked.`;
}

/** Refusals no Whisparr root folder is at fault for. Each listed file names its own cause. */
export function importRefusalsWithNoReportedRootSentence(count: number): string {
  return `${String(count)} ${count === 1 ? "file has" : "files have"} not reached your library.`;
}

/** Files Whisparr reported that Cove's catch-up could not take, and has already moved past. */
export function importsPassedOverSentence(count: number, when: string | null): string {
  const files = count === 1 ? "file" : "files";
  const them = count === 1 ? "it" : "them";
  const passedOver = `${String(count)} ${files} Whisparr reported could not be taken in, and Cove's regular catch-up has moved past ${them}, so it will not try ${them} again.`;
  return when === null ? passedOver : `${passedOver} Most recently ${when}.`;
}

/** The section holding every folder whose Whisparr path is not Cove's own to work out. */
export const FOLDER_AGREEMENT_TITLE = "Where Whisparr holds your folders";

/** What the section is for, and which folders reach it. */
export const FOLDER_AGREEMENT_DESCRIPTION =
  "Whisparr reaches your files at its own paths. Listed here are the folders Cove couldn't work out, and the ones you set.";

/** The read behind the section failed, so which folders are listed is not known. */
export const FOLDER_AGREEMENT_UNREADABLE = "Cove could not read where Whisparr holds your folders.";

/** The closed folder row's summary: how many folders it lists. */
export function folderAgreementCountSummary(count: number): string {
  return count === 1 ? "1 folder listed." : `${String(count)} folders listed.`;
}

/** What the reader types: where the connected instance holds this one folder. */
export const FOLDER_AGREEMENT_PATH = "Where Whisparr holds this folder";

/** What the field takes, and what leaving it blank does. */
export const FOLDER_AGREEMENT_PATH_HELPER = "Leave it blank to let Cove work the path out again.";

/** The control that states the path. */
export const FOLDER_AGREEMENT_SAVE = "Save";

/** The control that opens the path field under a folder with nothing outstanding. */
export const FOLDER_AGREEMENT_CHANGE = "Change";

/** The control on a line where withdrawing the path in force is the only thing that can be done. */
export const FOLDER_AGREEMENT_WITHDRAW = "Withdraw this path";

/** Why nothing under one prompt can act while its own save is in flight. */
export const FOLDER_AGREEMENT_SAVE_IS_RUNNING = "Cove is checking this path with Whisparr.";

/** The stated path is working, so the folder is listed to be reviewed rather than acted on. */
export const FOLDER_AGREEMENT_SETTLED = "Settled";

/** Cove could not work the path out, and a stated one would settle it. */
export const FOLDER_AGREEMENT_NEEDS_A_PATH = "Needs a path";

/** Nothing under the folder can be asked about, so no stated path would change anything. */
export const FOLDER_AGREEMENT_NOTHING_TO_SETTLE = "Needs a scanned video";

/** Stands where a folder's Whisparr path would be, so a row always reads as a pair. */
export const FOLDER_AGREEMENT_NO_PATH_YET = "no path yet";

/** No candidate path held a file of the size the library holds. */
export const FOLDER_NOTHING_RESOLVED =
  "Whisparr holds no file of the right size at any path Cove asked it about.";

/** Several candidates held one, so which of them the folder means was not settled. */
export const FOLDER_MORE_THAN_ONE_RESOLVED =
  "Several paths hold the file and Cove can't tell them apart. State the path to settle it.";

/** The instance declares no folder of its own to rebuild a path under. */
export const FOLDER_INSTANCE_DECLARES_NO_ROOT =
  "Whisparr declares no folder of its own, so Cove had nothing to build a path from.";

/** Cove holds no file under this folder to establish the agreement from. Nothing is misconfigured. */
export const FOLDER_NO_FILE_TO_PROBE_WITH =
  'Cove has not scanned a video in this folder yet, so it cannot ask Whisparr about it. Put one video in it and scan the library. Then press "Check again" at the top of this page.';

/** The instance was asked and its answer could not be read, which is not an answer of no. */
export const FOLDER_PROBE_COULD_NOT_BE_READ =
  "Whisparr did not answer when Cove asked about this folder.";

/** The folder sits under none of the host's own library folders. */
export const FOLDER_UNDER_NO_LIBRARY_ROOT =
  "This folder is under none of Cove's own library folders.";

/** The probe run against a stated path resolved, so the path is now in use. */
export const FOLDER_SAVE_STORED =
  "Whisparr holds this folder there. Cove uses that path from the next run.";

/** A blank path removed the stated one, so Cove works the path out for itself again. */
export const FOLDER_SAVE_REMOVED = "Cove works Whisparr's path out for itself again.";

/** The path named is none of Cove's own library folders, so it could never be asked about. */
export const FOLDER_SAVE_NOT_A_LIBRARY_ROOT =
  "That is none of Cove's own library folders, so nothing was saved.";

/** No instance is connected, so the path could not be put to one. */
export const FOLDER_SAVE_NOT_CONFIGURED =
  "No Whisparr is connected, so Cove could not check that path.";

/** The save itself did not reach Cove, so nothing was established either way. */
export const FOLDER_SAVE_DID_NOT_REACH = "Cove could not save that path. Nothing was changed.";

/** The label on the disclosure holding the paths the instance was asked about. */
export function folderAgreementTriedSummary(count: number): string {
  return `Paths Cove asked Whisparr about (${String(count)})`;
}

/** The paths the instance was asked about, or a statement that it was asked about none. */
export function folderAgreementTriedSentence(tried: readonly string[]): string {
  if (tried.length === 0) {
    return "Cove asked Whisparr about no path at all.";
  }
  return `Cove asked Whisparr about ${listWithAnd(tried)}.`;
}

/** The card holding every stored setting, each in a row that opens. */
export const OPTIONS_TITLE = "Options";

/** The row holding the callback address and the two ways of handing it over. */
export const WEBHOOK_SECTION_TITLE = "Import webhook";

/** The row holding what an import and a Cove scan do with a file. */
export const IMPORTS_AND_SCANS_TITLE = "Imports and scans";

/** What the reader types: the address to hand the instance. */
export const WEBHOOK_ADDRESS = "Callback address";

/** The one reason to edit the address, and what to leave alone while doing it. */
export const WEBHOOK_ADDRESS_HELPER =
  "Change the address only if Whisparr reaches Cove somewhere other than you do. Leave the path as it is.";

/** Opens the address and the by-hand details, which most people never need. */
export const WEBHOOK_MORE = "Use another address, or add the webhook by hand";

/** The control that puts the address on the clipboard, for pasting into Whisparr by hand. */
export const WEBHOOK_COPY = "Copy URL";

/**
 * How to add the webhook in Whisparr by hand, in Whisparr's own field names. The secret goes in a
 * header rather than the address, where proxies can log it.
 */
export const WEBHOOK_BY_HAND =
  "To add the webhook in Whisparr yourself, paste the URL into Webhook URL. Under Headers, add this header too.";

/** The control that puts the header's value, the callback secret, on the clipboard. */
export const WEBHOOK_COPY_SECRET = "Copy header value";

/** Why that control cannot be pressed while the field is empty. */
export const WEBHOOK_NOTHING_TO_COPY = "There is no callback address to copy.";

/** The register control while the registration it started is in flight. */
export const WEBHOOK_REGISTERING = "Registering…";

/** The same control at rest. */
export const WEBHOOK_REGISTER = "Register in Whisparr";

/** That read failed, which is not the same as the instance holding no callback. */
export const WEBHOOK_STATUS_NOT_READ = "Cove could not read the callback status.";

/** The address is on the clipboard. */
export const WEBHOOK_ADDRESS_COPIED = "Copied.";

/** The clipboard was not there to write to, so the text has to be taken by hand. */
export const WEBHOOK_CLIPBOARD_NOT_REACHED =
  "Cove could not reach the clipboard - select the text and copy it.";

/**
 * The registration request did not get through, which says nothing about what the instance holds.
 *
 * @param message Cove's own account of why the request failed
 */
export function webhookRegistrationFailedSentence(message: string): string {
  return `Cove could not register the callback: ${message}`;
}

/**
 * The instance answered and declined.
 *
 * Carries Whisparr's own words, so the refusal reports what it said rather than a guess.
 *
 * @param refusal what the instance said, in its own spelling
 */
export function webhookRefusedSentence(refusal: string): string {
  return `Whisparr refused it: ${refusal}`;
}

/**
 * The callback status before Cove has looked.
 *
 * Never merged with the not-registered sentence below. "Not looked yet" and "not there" send a
 * reader somewhere different.
 */
export const CALLBACK_NOT_CHECKED_YET = "Cove has not checked the import webhook yet.";

/** @see CALLBACK_NOT_CHECKED_YET */
export const CALLBACK_NOT_REGISTERED = "Whisparr does not have Cove's import webhook.";

/**
 * Registered, and no import has arrived through it. Its own sentence rather than a shade of the one
 * below: the combination is the tell for an address mismatch, and plain success would hide it.
 */
export const CALLBACK_REGISTERED_WITH_NO_EVENTS =
  "Import webhook registered. No import has reached Cove through it yet.";

/**
 * Registered, and when the last import arrived through it. Whisparr's own test of the address is
 * not an import and does not count.
 *
 * @param when how long ago it arrived, as the page words an age
 */
export function callbackLastImportSentence(when: string): string {
  return `Import webhook registered. Last import: ${when}.`;
}

/**
 * What this Cove may do to itself when Whisparr calls the address.
 *
 * Said before the gesture, not after it, and it opens on what the reader would lose rather than on
 * the mechanism: a warning nobody reaches the end of warns nobody. Whisparr checks a webhook by
 * posting to it. A Cove holding an owner account while sign-in is off can read that call as an
 * instance reachable from outside its own machine: it turns sign-in on, keeps it on, and signs out
 * the person configuring this. Whether it does depends on the address, where the call comes from
 * and the host's own trusted-host list, so this is a warning rather than a refusal.
 */
export const REGISTRATION_WOULD_LOCK_COVE_DOWN =
  "Set a password under Security & Access first. Registering can turn on Cove's sign-in and sign you out.";

/**
 * The callback address names this machine. Said as a warning rather than a refusal: a Whisparr on
 * the same machine outside a container does reach it.
 */
export const CALLBACK_ADDRESS_IS_LOCAL =
  "A Whisparr in a container cannot reach this address. Enter the name Whisparr reaches Cove at, such as host.docker.internal.";

/** Why the register control cannot be pressed while the one already asked for is unanswered. */
export const REGISTRATION_IS_STILL_RUNNING = "This registration is still running.";

/** Why there is nothing to register: no address has been typed. */
export const NOTHING_TO_REGISTER = "There is no callback address to register.";

/**
 * The standing note, shown while deliveries still carry the callback secret in the address.
 *
 * There is no dismiss control. The note goes when the fact goes.
 */
export const LESS_PRIVATE_FORM_NOTE =
  "The callback secret is travelling in the address, where proxies can log it. Register again here to move it out.";

/** Heads the choice of what a replacement file does to a scene Cove already holds. */
export const UPGRADE_TITLE = "When Whisparr replaces a file";

/** The default choice, named for what it leaves behind. */
export const UPGRADE_KEEP_BOTH = "Keep both files";

/** The other choice, under the same rule. */
export const UPGRADE_KEEP_ONLY_THE_NEW_FILE = "Keep only the new file";

/** What the default upgrade behaviour does, in the terms the reader sees the result in. */
export const UPGRADE_KEEPS_BOTH_FILES =
  "Both files stay, until Cove's next scan notices the old one is gone. Nothing is removed from disk.";

/** What the other upgrade behaviour does. */
export const UPGRADE_DROPS_THE_SUPERSEDED_FILE =
  "The new file replaces the old one in the scene. The old file stays on disk for Whisparr to remove.";

/** The closed imports-and-scans row's summary: both stored choices. */
export function importsAndScansSummary(behavior: UpgradeBehavior, linkAfterScan: boolean): string {
  const kept = behavior === "add" ? UPGRADE_KEEP_BOTH : UPGRADE_KEEP_ONLY_THE_NEW_FILE;
  const linked = linkAfterScan
    ? "New files are linked after each scan."
    : "New files are not linked after a scan.";
  return `${kept}. ${linked}`;
}

/** Nothing was tried, because the address has no scheme Cove can send a request over. */
export const CONNECT_NOT_CONFIGURED =
  "Enter the full Whisparr address, starting with http:// or https://, then try again.";

/** Something answered and turned the key down. Sends the user to the key, not to the address. */
export const CONNECT_KEY_REJECTED =
  "Whisparr turned that API key down. Check the key and try again.";

/** Nothing answered at all. Sends the user to the address and to Whisparr itself. */
export function connectUnreachableSentence(address: string | null): string {
  return `Nothing answered at ${address ?? "that address"}. Check the address and port, and that Whisparr is running.`;
}

/** Something answered, but not as the Whisparr API. */
export function connectNotTheWhisparrApiSentence(address: string | null): string {
  return `${address ?? "That address"} answered, but not as a Whisparr API. Check that it points at Whisparr itself.`;
}

/**
 * The Whisparr API answered on a version this product does not manage, or another application
 * answered in its place.
 */
export function connectVersionNotManagedSentence(
  version: string | null,
  otherApplication: string | null,
): string {
  const found = version ?? "an unnamed version";
  return otherApplication === null
    ? `That instance is Whisparr ${found}. Whisparr Sync works only with Whisparr v5. Whisparr v5 has no release channel yet, so use a develop build.`
    : `That instance is ${otherApplication} ${found}, not Whisparr.`;
}

/** The row holding the instance Cove works against. */
export const CONNECT_TITLE = "Connection";

/** Why the test cannot be started again while the one already asked for is unanswered. */
export const TEST_IS_STILL_RUNNING = "This test is still running.";

/** Why there is nothing to test: no address has been typed, so nothing could be reached. */
export const CONNECT_NEEDS_AN_ADDRESS_FIRST = "Enter the Whisparr address first.";

/**
 * Why a typed address cannot be tested on its own. A stored key cannot be sent back out, so a test
 * of an address that is not the stored one needs a key typed beside it.
 */
export const CONNECT_NEEDS_A_KEY_FOR_THIS_ADDRESS =
  "Enter the Whisparr API key to test this address.";

/** What the reader types: where Cove reaches the instance. */
export const CONNECT_ADDRESS = "Whisparr address";

/** What the address field takes, including the part a reader leaves out most often. */
export const CONNECT_ADDRESS_HELPER = "Where Cove itself reaches Whisparr, including the port.";

/**
 * An example address, standing in the empty field. The e2e specs locate the field by it. Plain
 * http is the scheme Whisparr serves on that port by default, and nothing is requested from it.
 */
export const CONNECT_ADDRESS_PLACEHOLDER = "http://whisparr:6969"; // NOSONAR

/** What the reader types: the key the instance issued. */
export const CONNECT_API_KEY = "API key";

/** What leaving the key field blank does. */
export const CONNECT_API_KEY_HELPER = "Leave blank to keep the stored key.";

/** Where the key is found, stated while none is stored. */
export const CONNECT_API_KEY_WHERE = "In Whisparr, open Settings, then General.";

/** The disclosure holding the web address, which most readers leave alone. */
export const CONNECT_WEB_ADDRESS_SUMMARY = "My browser opens Whisparr at another address";

/** What the reader types: where a browser opens Whisparr's own pages. */
export const CONNECT_WEB_ADDRESS = "Whisparr web address";

/** What the web address is for, and what leaving it blank does. */
export const CONNECT_WEB_ADDRESS_HELPER =
  "Where your browser opens Whisparr, for the Open in Whisparr links. Include http:// or https://. Leave blank to use the Whisparr address.";

/** The control that drops the stored key at the next save. */
export const CONNECT_CLEAR_STORED_KEY = "Clear stored key";

/** The control that takes that back, on a draft that would drop the key. */
export const CONNECT_KEEP_STORED_KEY = "Keep stored key";

/** The test control while the test it started is in flight. */
export const CONNECT_TESTING = "Testing…";

/** The same control at rest. */
export const CONNECT_TEST = "Test connection";

/** What the next save does to the key, where the draft drops it. */
export const KEY_WILL_BE_REMOVED_ON_SAVE = "Key will be removed when you save";

/** What the next save does to the key, where the draft carries a typed one. */
export const NEW_KEY_WILL_BE_SAVED = "New key will be saved";

/**
 * What the test is working on, said while it runs.
 *
 * @param address the address being tested, as the form holds it
 */
export function connectTestingSentence(address: string): string {
  return `Testing ${address}`;
}

/**
 * The test itself never ran, which says nothing about the instance.
 *
 * @param message Cove's own account of why the request failed
 */
export function connectTestDidNotRunSentence(message: string): string {
  return `Cove could not run the test: ${message}`;
}

/**
 * The instance answered.
 *
 * The version is the instance's own string, unformatted. Reformatting it would report a version no
 * instance runs.
 *
 * @param version the version the instance reported
 */
export function connectedSentence(version: string | null): string {
  return `Connected to Whisparr ${version ?? ""}`;
}

/** That a key is held. Never any part of the key itself. */
export const KEY_IS_SET = "Key is set";

/**
 * Which instance Cove works with, under the sentence that says the setup is complete.
 *
 * @param version the instance's own version string, or null where no test has read one
 * @param address where Cove reaches it
 */
export function connectedInstanceSentence(version: string | null, address: string): string {
  return version === null ? `Whisparr at ${address}.` : `Whisparr ${version} at ${address}.`;
}

/**
 * When the instance last answered a connection test of the stored address. Other requests to
 * Whisparr do not move it, so the sentence names the test.
 *
 * @param when how long ago it answered, as the page words an age
 */
export function lastReachableSentence(when: string): string {
  return `Whisparr last answered a connection test ${when}.`;
}

/** The link to the page in Whisparr that holds the setting a check names. */
export const OPEN_WHISPARR_SETTINGS = "Open in Whisparr";

/** Heads the setup card until the setup is ready. */
export function setupStepsLeftTitle(count: number): string {
  return count === 1 ? "1 step left" : `${String(count)} steps left`;
}

/** The first setup step. */
export const SETUP_STEP_CONNECT = "Connect to Whisparr";

/** The control that takes the first step while no connection is stored. */
export const SETUP_CONNECT = "Connect";

/** What Connect does. */
export const SETUP_CONNECT_HELPER = "Cove tests the address and key, then saves them.";

/** The second setup step. */
export const SETUP_STEP_WEBHOOK = "Register the import webhook";

/** The third setup step. */
export const SETUP_STEP_CHECKS = "Check folders and Whisparr settings";

/** Read out on a done step in place of its number. */
export const SETUP_STEP_DONE = "Done";

/** What the bar at the foot of the settings page heads its summary of the edits with. */
export const UNSAVED_CHANGES = "Unsaved changes";

/** The names the save bar calls an unsaved field by, each named as its own control is. */
export const FIELD_NAME_ADDRESS = "the Whisparr address";

/** @see FIELD_NAME_ADDRESS */
export const FIELD_NAME_API_KEY = "the API key";

/** @see FIELD_NAME_ADDRESS */
export const FIELD_NAME_WEB_ADDRESS = "the Whisparr web address";

/** @see FIELD_NAME_ADDRESS */
export const FIELD_NAME_UPGRADE_BEHAVIOR = "the replacement-file behaviour";

/** @see FIELD_NAME_ADDRESS */
export const FIELD_NAME_LINK_AFTER_SCAN = "linking new files after a scan";

/**
 * Which fields the save bar reports unsaved.
 *
 * @param names the field names, in the order the page draws the controls that hold them
 */
export function unsavedFieldsSentence(names: readonly string[]): string {
  const list = listWithAnd(names);
  return `${list.charAt(0).toUpperCase()}${list.slice(1)} ${
    names.length === 1 ? "is" : "are"
  } not saved yet.`;
}

/** What the bar says once a save has landed. */
export const SETTINGS_SAVED = "Settings saved.";

/**
 * A save that did not land, said on the bar that sent it.
 *
 * @param message Cove's own account of why the save failed
 */
export function settingsSaveFailedSentence(message: string): string {
  return `Cove could not save: ${message}`;
}

/** The whole page until the stored settings have arrived. */
export const SETTINGS_ARE_BEING_READ = "Reading the stored settings…";

/** The whole page where the stored settings could not be read. */
export const SETTINGS_COULD_NOT_BE_READ =
  "Cove could not read the Whisparr Sync settings. Reload the page to try again.";

/** The card holding how much of the library the instance knows about, named at its head. */
export const SYNC_TITLE = "Sync your library to Whisparr";

/** What the count control is called before any result exists. */
export const SYNC_COUNT = "Count what would sync";

/** The three figures, each naming its own noun so no number has a plural to disagree with. */
export const SYNC_NOT_YET_IN_WHISPARR = "Not yet in Whisparr";

/** @see SYNC_NOT_YET_IN_WHISPARR */
export const SYNC_ALREADY_IN_WHISPARR = "Already in Whisparr";

/**
 * @param source the source the count was read in
 * @see SYNC_NOT_YET_IN_WHISPARR
 */
export function syncSkippedLabel(source: MetadataSource): string {
  return `Skipped, no ${SOURCE_NAME[source]} ID`;
}

/**
 * Of what Whisparr already holds, how much it records no file for. Those are what a run still has
 * to hand over once there is nothing left to register.
 */
export function syncNoFileRecordedSentence(count: number): string {
  return `${groupThousands(count)} with no file recorded`;
}

/**
 * What the skipped row means, and what a reader can do about it.
 *
 * @param source the source the count was read in
 */
export function syncSkippedReason(source: MetadataSource): string {
  const name = SOURCE_NAME[source];
  return `Whisparr finds scenes only by their ${name} ID, so Cove skips videos with no ${name} Remote ID. Use Cove's Tagger to match more videos to ${name}, then count again.`;
}

/**
 * The name of the link from the skipped figure to the videos it counts.
 *
 * @param count the skipped figure
 */
export function syncShowSkippedVideos(count: number): string {
  return `Show the ${groupThousands(count)} skipped ${count === 1 ? "video" : "videos"} in Cove`;
}

/**
 * When the figures above were taken, and what to do about the ones the run skips.
 *
 * @param when how long ago the count was taken, as the page words an age
 * @param source the source the count was read in
 */
export function syncCountedSentence(when: string, source: MetadataSource): string {
  return `Counted ${when}. ${syncSkippedReason(source)}`;
}

/** While the count runs. */
export const SYNC_COUNTING = "Counting what would sync.";

/** Before any count. */
export const SYNC_NOTHING_COUNTED_YET = "Nothing has been counted yet.";

/** Where the counts were while a run is in flight: the run forgot them, and counts again at its end. */
export const SYNC_COUNTS_AGAIN_WHEN_IT_ENDS = "Cove counts again when the sync ends.";

/** A count that did not finish, however it failed. */
export const SYNC_COUNT_DID_NOT_FINISH =
  "Cove could not finish counting what would sync. Nothing was changed; try again shortly.";

/** The count a sync takes when it ends, when that count did not finish. */
export const SYNC_RECOUNT_DID_NOT_FINISH =
  "The sync finished, but Cove could not count again after it. Count what would sync to try again.";

/** Why the count control cannot be pressed while a count is in flight. */
export const SYNC_IS_COUNTING = "Cove is counting what would sync.";

/** What the sync control is called, and the words its confirmation is titled with. */
export const SYNC_LIBRARY = "Sync library to Whisparr";

/** What the sync card offers, stated under its title. */
export const SYNC_REGISTERS_THE_SCENES_YOU_OWN =
  "Add the scenes you have to Whisparr and link your files to them. Whisparr then does not list them as missing.";

/** Why the sync card offers only a count while a setup step is outstanding. */
export const SYNC_AFTER_SETUP = "You can sync when setup is done.";

/** The monitor choice, made at press time rather than stored. */
export const SYNC_ALSO_MONITOR = "Also monitor your scenes in Whisparr";

/** Why the sync control cannot be pressed before a count exists. */
export const SYNC_NEEDS_A_COUNT_FIRST =
  "Count what would sync first, so this can say how many scenes it will offer.";

/**
 * Why there is nothing for the sync control to do.
 *
 * A run registers and then hands files over, so both halves have to be spent before there is
 * nothing left. Naming registration alone left a reader with a half-done library and a control
 * they could not press.
 */
export const SYNC_NOTHING_LEFT_TO_SYNC =
  "Whisparr already holds every identified scene in your library, with a file for each.";

/** Why nothing on the sync side can act while a run is in flight. Points at the progress surface. */
export const SYNC_ALREADY_RUNNING =
  "A library sync is already running. Follow it with the Jobs button in Cove's top bar.";

/** Why nothing on the sync side can act while the enqueue itself is in flight. */
export const SYNC_IS_STARTING = "Cove is starting the sync.";

/**
 * When a library run last finished.
 *
 * @param when how long ago it finished, as the page words an age
 */
export function syncLastSyncedSentence(when: string): string {
  return `Last synced ${when}.`;
}

/** The reason the confirmation exists, stated at every size. */
export const SYNC_DOWNLOADS_NOTHING = "Adding a scene downloads nothing.";

/**
 * What the confirmation covers: the scenes the run adds, and the ones already in Whisparr that it
 * links files to. A side with nothing in it is left out.
 */
export function syncOffersScenes(adds: number, alreadyThere: number): string {
  const scenes = (count: number) => `${groupThousands(count)} ${count === 1 ? "scene" : "scenes"}`;
  if (adds === 0 && alreadyThere === 0) return "Adds no scenes to Whisparr";
  if (adds === 0) return `Links your files to the ${scenes(alreadyThere)} already in Whisparr`;
  const added = `Adds ${groupThousands(adds)} new ${adds === 1 ? "scene" : "scenes"} to Whisparr`;
  const linked = `and links your files to ${adds === 1 ? "it" : "them"}`;
  return alreadyThere === 0
    ? `${added} ${linked}`
    : `${added} ${linked} and to the ${groupThousands(alreadyThere)} already there`;
}

/**
 * What the confirmation says about the entries the run passes over, where the count found any.
 *
 * Follows what the run covers rather than standing alone, so it opens on a comma.
 */
export function syncSkips(count: number): string {
  return `, skipping ${groupThousands(count)} it can't identify`;
}

/**
 * What the run still has to hand over, stated where the count found any. The verb follows the
 * count.
 *
 * Names where the figure was counted rather than saying "of them". It follows the clause about
 * what the run skips, so "them" read as the skipped ones, which is the opposite set.
 */
export function syncStillToHandOver(count: number): string {
  return `${groupThousands(count)} of those ${count === 1 ? "has" : "have"} no file in Whisparr yet.`;
}

/** What the monitor choice adds to the run. */
export const SYNC_ALSO_MONITORS_EACH = "Each is marked monitored.";

/** What the run does about monitoring with the choice off. */
export const SYNC_MONITORS_NOTHING = "Nothing is monitored.";

/** The stored choice to link the files each Cove library scan adds. */
export const SYNC_LINK_AFTER_SCAN = "Link new files after each Cove scan";

/**
 * What that choice does. A scan adds a file before anyone identifies its scene, so the copy says that
 * identifying the scene afterwards also links the file.
 */
export const SYNC_LINK_AFTER_SCAN_HELPER =
  "Cove links each new file to its scene in Whisparr, if Whisparr has that scene. A file you identify later is linked when you identify it.";

/** What monitoring a scene Whisparr has a file for can still download. */
export const SYNC_MONITORED_MAY_UPGRADE =
  "Whisparr may then download a better copy of a monitored scene, if its quality profile allows upgrades.";

/**
 * What the run does with the files after it has registered.
 *
 * States the mechanism and both its preconditions, as the per-entity control does. Both settings
 * are the instance's: with hard links off every matched file would be copied in full rather than
 * linked, and with renaming on the instance moves what it takes in out of the folder it was handed.
 * What happens when a precondition is unmet is not spelled out: "needs" carries it, and the run's
 * own ending names each entry it left alone.
 */
export const SYNC_ALSO_LINKS_WHAT_YOU_OWN =
  "Linking uses no extra disk space. It needs hard links on and renaming off in Whisparr.";

/** An age under a minute. */
export const JUST_NOW = "just now";

/** An age in minutes, which reads "min" whatever the count. */
export function minutesAgo(count: number): string {
  return `${String(count)} min ago`;
}

/** An age in hours. */
export function hoursAgo(count: number): string {
  return `${String(count)} hour${count === 1 ? "" : "s"} ago`;
}

/**
 * The month names the date form draws on.
 *
 * A table rather than the platform locale formatter: a locale-dependent rendering shows the same
 * instant differently in two places and gives a test nothing fixed to assert.
 */
const MONTHS = ["Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec"];

/**
 * An instant too old to read as an age.
 *
 * @param day the day of the month
 * @param monthIndex the month, counted from zero as the platform counts it
 * @param year the full year
 */
export function dateSentence(day: number, monthIndex: number, year: number): string {
  return `${String(day)} ${MONTHS[monthIndex]} ${String(year)}`;
}

/** The heading over the list of Whisparr's own health messages, in Whisparr's word. */
export const HEALTH_TITLE = "Whisparr health";

/** Whisparr answered with no problem to report. */
export const HEALTH_NO_ISSUES = "Whisparr reports no issues.";

/** The health read produced no list. */
export const HEALTH_UNREADABLE = "Cove can't read Whisparr's health messages. Try again shortly.";

/** The link beside a message to the page Whisparr names for it, in Whisparr's word. */
export const HEALTH_WIKI = "Wiki";

/** The dashboard widget's heading, and the name it is offered under. */
export const WIDGET_TITLE = "Whisparr";

/** Every setup check passed or only warned. */
export const WIDGET_SET_UP = "Whisparr Sync is set up.";

/**
 * How many downloads Whisparr's queue holds, in Whisparr's own words for its queue.
 *
 * @param count the number Whisparr's own queue badge shows by default
 */
export function widgetQueueSentence(count: number): string {
  if (count === 0) return "Queue is empty.";
  if (count === 1) return "1 queue item.";
  return `${groupThousands(count)} queue items.`;
}

/** Whisparr is set up and its queue did not answer. */
export const WIDGET_QUEUE_UNREADABLE = "Cove can't read Whisparr's queue. Try again shortly.";

/**
 * When the last import reached Cove.
 *
 * @param when how long ago it arrived, as the page words an age
 */
export function widgetLastImportSentence(when: string): string {
  return `Last import: ${when}.`;
}

/** No import has reached Cove through the webhook. */
export const WIDGET_NO_IMPORT_YET = "No import has reached Cove yet.";

/** Opens this extension's settings page, where each problem is stated and fixed. */
export const WIDGET_OPEN_SETTINGS = "Open Whisparr Sync settings";
