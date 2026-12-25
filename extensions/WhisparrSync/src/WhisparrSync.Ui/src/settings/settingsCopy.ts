/** The settings page's specified sentences. */
import type {
  ImportRefusalCause,
  MetadataSource,
  PerformersInWhisparr,
  SetupCheckKind,
  UpgradeBehavior,
  SetupFailureReason,
  SetupSetting,
  WhisparrRenamingView,
} from "../wire";
// The e2e specs load this module under Node, which resolves only an explicit extension.
import {
  INSTANCE_OFFERS_NO_ROOT_FOLDER,
  SETUP_CHECK_NAME,
  SOURCE_NAME,
  groupThousands,
} from "../common/ui/copy.ts";

/** "a", "a and b", "a, b and c". */
function listWithAnd(items: readonly string[]): string {
  return items.length === 1 ? items[0] : `${items.slice(0, -1).join(", ")} and ${items.at(-1)}`;
}

/** Heads the card of files Whisparr imported that Cove did not import. */
export const IMPORT_THESE_FILES = "Cove did not import these files from Whisparr";

/** Heads the same card when it lists no file by name. */
export const IMPORT_SOME_FILES = "Cove did not import some files from Whisparr";

/** Under the heading while a listed file offers Try again. */
export const IMPORT_FIX_THEN_TRY_AGAIN =
  "Fix the reason, then select Try again. Nothing is downloaded.";

/** Clears every listed file and the count of the files not listed. Nothing is imported. */
export const IMPORT_DISMISS = "Dismiss all";

/** What the confirmation in front of Dismiss all states. */
export const IMPORT_DISMISS_CONFIRM = "Cove stops listing these files. No file is deleted.";

/** On the Try again that was pressed, until its answer arrives. */
export const IMPORT_TRYING_AGAIN = "Trying again";

/** The import ran again for this file and refused it again. Its group's heading says why. */
export const IMPORT_TRIED_AGAIN_REFUSED = "Cove tried again and could not import this file.";

/** The import ran again and was held: Cove has no metadata server for Whisparr's source. */
export const IMPORT_TRIED_AGAIN_HELD =
  "Cove needs a metadata server to import this file. Add one in Settings → Data Sources & Data → Metadata Servers.";

/** A press that got no answer from Cove. */
export const IMPORT_NOT_FINISHED = "Cove could not finish this. Try again.";

/** Under a listed file whose import cannot run again. */
export const IMPORT_CANNOT_TRY_AGAIN = "Cove cannot try this file again.";

/** The read behind the card failed with no list to show in its place. */
export const IMPORT_NOT_CHECKED = "Cove could not check for files it did not import";

/** Why Cove refused a file, as the card groups the files. */
export interface ImportReason {
  readonly heading: string;
  /** What the person does about it, naming a place as `PlaceSentence` reads one. */
  readonly nextStep: string;
}

const NO_SCENE_FOUND = "Cove could not tell which scene the file belongs to";

/**
 * In the order the card draws them. Total by type, so a cause added to the wire enum fails the build
 * instead of listing its files nowhere.
 */
export const IMPORT_REASONS: Record<ImportRefusalCause | "noSceneId", ImportReason> = {
  notFoundUnderAnyRoot: {
    heading: "Not found in a library path",
    nextStep: "Add the folder as a library path in Settings → Library → Paths & Storage.",
  },
  ambiguousCandidates: {
    heading: "Found in more than one library path",
    nextStep: "Keep one copy, or remove the extra path in Settings → Library → Paths & Storage.",
  },
  unreadable: {
    heading: "Cove's own import failed",
    nextStep: "The reason is in Settings → System Info → Logs.",
  },
  notPlacedInLibrary: {
    heading: "Cove could not put the file in your library",
    nextStep:
      "It is still where Whisparr put it. Copy it into a library path, then run a library scan.",
  },
  outsideWhisparrRootFolders: {
    heading: "Outside Whisparr's root folders",
    nextStep: "Add the folder as a root folder in Whisparr's Settings → Media Management.",
  },
  noWhisparrRootFolders: {
    heading: "Whisparr gave Cove no root folder",
    nextStep: "Check that there is one in Whisparr's Settings → Media Management.",
  },
  noLibraryFolders: {
    heading: "Cove had no library path",
    nextStep: "Add one in Settings → Library → Paths & Storage.",
  },
  importUnavailable: {
    heading: "Cove's import was not available",
    nextStep: "If Try again fails, run a library scan.",
  },
  ambiguousIdentity: {
    heading: "More than one video has the scene's ID",
    nextStep: "Select those videos on the Videos page, then select Merge.",
  },
  heldWithoutScene: {
    heading: NO_SCENE_FOUND,
    nextStep: `Add the scene's ID to the scene's video, under "Remote IDs" on its Edit tab.`,
  },
  // Try again reads the scene from what Whisparr sent, so an ID added to a video changes nothing.
  noSceneId: {
    heading: NO_SCENE_FOUND,
    nextStep: "Whisparr did not send an ID for the scene.",
  },
  heldByAnotherVideo: {
    heading: "Cove has the file on a different video",
    nextStep:
      "If both videos are the same scene, select them on the Videos page, then select Merge.",
  },
};

/** @param path the file Try again brought into the library, as Whisparr spells it */
export function importedFile(path: string): string {
  return `${path.split(/[\\/]/).at(-1) ?? path} is in your Cove library.`;
}

/** @param besideAList whether the card also lists files by name */
export function importFilesNotListed(besideAList: boolean): string {
  return `${besideAList ? "More" : "These"} files are not listed here. A scan in Settings → Operations → Scan & Generate adds files that are in a library path and that Cove does not have yet.`;
}

/** The section holding every folder whose Whisparr path is not Cove's own to work out. */
export const FOLDER_AGREEMENT_TITLE = "Folder paths in Whisparr";

/** What the section is for. */
export const FOLDER_AGREEMENT_DESCRIPTION =
  "Enter the path Whisparr uses for each library path that Cove cannot match.";

/** The read behind the section is in flight. */
export const FOLDER_AGREEMENT_READING = "Cove is reading the folder paths.";

/** The read behind the section failed, so which folders are listed is not known. */
export const FOLDER_AGREEMENT_UNREADABLE = "Cove could not read the folder paths in Whisparr.";

/** The closed folder row's summary: how many folders it lists. */
export function folderAgreementCountSummary(count: number): string {
  return count === 1 ? "1 folder." : `${String(count)} folders.`;
}

/** What the reader types: where the connected instance holds this one folder. */
export const FOLDER_AGREEMENT_PATH = "Path in Whisparr";

/** What leaving the field blank does. */
export const FOLDER_AGREEMENT_PATH_HELPER = "Leave blank to let Cove find the path again.";

/** The control that states the path. */
export const FOLDER_AGREEMENT_SAVE = "Save";

/** The control that opens the path field under a folder with nothing outstanding. */
export const FOLDER_AGREEMENT_CHANGE = "Change";

/** The same control while the path field is open, which closes it. */
export const FOLDER_AGREEMENT_CANCEL = "Cancel";

/** The control on a line where withdrawing the path in force is the only thing that can be done. */
export const FOLDER_AGREEMENT_WITHDRAW = "Remove this path";

/** Why nothing under one prompt can act while its own save is in flight. */
export const FOLDER_AGREEMENT_SAVE_IS_RUNNING = "Cove is checking this path with Whisparr.";

/**
 * The folder's path is working, so the folder is listed to be reviewed rather than acted on. Covers
 * a path Cove worked out itself as well as a stated one.
 */
export const FOLDER_AGREEMENT_SETTLED = "Path found";

/** Cove could not work the path out, and a stated one would settle it. */
export const FOLDER_AGREEMENT_NEEDS_A_PATH = "Needs a path";

/** Nothing under the folder can be asked about, so no stated path would change anything. */
export const FOLDER_AGREEMENT_NOTHING_TO_SETTLE = "Needs a scanned video";

/** No candidate path held a file of the size the library holds. */
export const FOLDER_NOTHING_RESOLVED =
  "Whisparr has no file of the right size at any path Cove asked about.";

/** Several candidates held one, so which of them the folder means was not settled. */
export const FOLDER_MORE_THAN_ONE_RESOLVED =
  "Whisparr has this file at more than one path. Enter the right one.";

/** The instance declares no folder of its own to rebuild a path under. */
export const FOLDER_INSTANCE_DECLARES_NO_ROOT = INSTANCE_OFFERS_NO_ROOT_FOLDER;

/** Cove holds no file under this folder to establish the agreement from. Nothing is misconfigured. */
export const FOLDER_NO_FILE_TO_PROBE_WITH =
  "Add one video to this folder and scan the library. Then select Check again.";

/** The instance was asked and its answer could not be read, which is not an answer of no. */
export const FOLDER_PROBE_COULD_NOT_BE_READ =
  "Cove could not read Whisparr's answer about this folder.";

/** The folder sits under none of the host's own library paths. */
export const FOLDER_UNDER_NO_LIBRARY_ROOT =
  "This folder is not in a Cove library path. Add it in Settings → Library → Paths & Storage, or remove it from Whisparr's root folders.";

/** The probe run against a stated path resolved, so the path is now in use. */
export const FOLDER_SAVE_STORED = "Path saved.";

/** A blank path removed the stated one, so Cove works the path out for itself again. */
export const FOLDER_SAVE_REMOVED = "Path removed. Cove finds the path itself again.";

/** The path named is none of Cove's own library paths, so it could never be asked about. */
export const FOLDER_SAVE_NOT_A_LIBRARY_ROOT =
  "That folder is not a Cove library path. Nothing was saved.";

/** No instance is connected, so the path could not be put to one. */
export const FOLDER_SAVE_NOT_CONFIGURED =
  "Whisparr is not connected. Cove could not check the path.";

/** The save itself did not reach Cove, so nothing was established either way. */
export const FOLDER_SAVE_DID_NOT_REACH = "Cove could not save that path. Nothing was changed.";

/**
 * A stated path under which no candidate held a file of the size the library holds.
 *
 * @param tried the paths the instance was asked about
 */
export function folderSaveNothingResolvedSentence(tried: readonly string[]): string {
  return `Whisparr has no file of the right size under ${listWithAnd(tried)}. Check the path and save again.`;
}

/** The label on the disclosure holding the paths the instance was asked about. */
export function folderAgreementTriedSummary(count: number): string {
  return `Paths Cove asked Whisparr about (${String(count)})`;
}

/** The paths the instance was asked about, or a statement that it was asked about none. */
export function folderAgreementTriedSentence(tried: readonly string[]): string {
  if (tried.length === 0) {
    return "Cove had no path to ask Whisparr about.";
  }
  return `Cove asked Whisparr about ${listWithAnd(tried)}.`;
}

/** The card holding every stored setting, each in a row that opens. */
export const OPTIONS_TITLE = "Options";

/** The row holding the address Whisparr reaches Cove at, and the webhook added by hand. */
export const WEBHOOK_SECTION_TITLE = "Import webhook";

/** The row holding what an import and a Cove scan do with a file. */
export const IMPORTS_AND_SCANS_TITLE = "Imports and scans";

/** What the webhook step does for the reader, said before its one control. */
export const WEBHOOK_STEP_BODY =
  "When Whisparr finishes a download, it tells Cove. Cove then adds the file to your library.";

/** The control that lets Cove find an address Whisparr reaches it at, and register the webhook there. */
export const WEBHOOK_CONNECT = "Connect Whisparr to Cove";

/** The same control while Whisparr tries the addresses. */
export const WEBHOOK_CONNECTING = "Connecting";

/** Said under the control while Whisparr tries the addresses Cove found. */
export const WEBHOOK_TRYING = "Whisparr is trying the addresses this computer has.";

/**
 * The webhook is registered at this address.
 *
 * @param address the address Whisparr was given for Cove, without the webhook's path
 */
export function webhookReachedSentence(address: string): string {
  return `Whisparr reaches Cove at ${address}.`;
}

/** Heads the list of addresses Whisparr could not reach. */
export const WEBHOOK_UNREACHED = "Whisparr could not reach Cove at these addresses:";

/**
 * One address Whisparr could not reach.
 *
 * @param reason "the connection was refused", "no answer", or Whisparr's own words
 */
export function unreachedLine(address: string, reason: string): string {
  return `${address} - ${reason}`;
}

/** The field for an address the reader knows Whisparr can reach. */
export const WEBHOOK_ADDRESS = "Address Whisparr can reach Cove at";

/** The shape of an address, shown in the empty field. */
export const WEBHOOK_ADDRESS_PLACEHOLDER = "http://192.168.1.10:5073"; // NOSONAR

/** What the address names. */
export const WEBHOOK_ADDRESS_HELPER =
  "The address of the computer Cove runs on, as Whisparr sees it, with Cove's port.";

/** The control that has Whisparr test the typed address, and registers the webhook there. */
export const WEBHOOK_TRY = "Try this address";

/** Opens the steps to add the webhook in Whisparr by hand, which most people never need. */
export const WEBHOOK_BY_HAND_TITLE = "Add the webhook in Whisparr yourself";

/** The full webhook URL to paste into Whisparr, in Whisparr's own field name. */
export const WEBHOOK_URL = "Webhook URL";

/** The control that puts the URL on the clipboard, for pasting into Whisparr by hand. */
export const WEBHOOK_COPY = "Copy URL";

/**
 * How to add the webhook in Whisparr by hand, in Whisparr's own field names. The secret goes in a
 * header rather than the address, where proxies can log it.
 */
export const WEBHOOK_BY_HAND =
  'Add a Webhook connection in Whisparr\'s Settings → Connect. Paste the URL into "Webhook URL". Add this header under "Headers".';

/** Stands where the webhook secret would be. The secret is shown only where it cannot be copied. */
export const WEBHOOK_SECRET_MASK = "••••••••";

/** The control that puts the header's value, the webhook secret, on the clipboard. */
export const WEBHOOK_COPY_SECRET = "Copy header value";

/** That read failed, which is not the same as the instance holding no webhook. */
export const WEBHOOK_STATUS_NOT_READ =
  "Cove could not read the webhook status. Select Check again.";

/** The URL is on the clipboard. */
export const WEBHOOK_ADDRESS_COPIED = "Copied.";

/** The clipboard was not there to write to, so the URL has to be taken by hand. */
export const WEBHOOK_CLIPBOARD_NOT_REACHED =
  "Cove could not copy. Select the URL and copy it yourself.";

/** The same failure for the header value. */
export const WEBHOOK_SECRET_CLIPBOARD_NOT_REACHED =
  "Cove could not copy. Select the value and copy it yourself.";

/** The registration request did not get through, which says nothing about what the instance holds. */
export const WEBHOOK_REGISTRATION_FAILED = "Cove could not register the webhook. Try again.";

/**
 * The instance answered and declined.
 *
 * Carries Whisparr's own words, so the refusal reports what it said rather than a guess.
 *
 * @param refusal what the instance said, in its own spelling
 */
export function webhookRefusedSentence(refusal: string): string {
  return `Whisparr refused the webhook. Whisparr said: ${refusal}`;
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
export const CALLBACK_REGISTERED_WITH_NO_EVENTS = "Import webhook registered. No import yet.";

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
 * Said before the gesture, not after it. Whisparr checks a webhook by posting to it. A Cove with
 * sign-in off can read that call as an instance reachable from outside its own machine: it turns
 * sign-in on and keeps it on. It then asks for the password, or, while the owner account has none,
 * asks for one to be set. Whether it does depends on the address, where the call comes from and the
 * host's own trusted-host list, so this is a warning rather than a refusal.
 */
export const REGISTRATION_WOULD_LOCK_COVE_DOWN =
  "Connecting Whisparr to Cove can turn on Cove's sign-in. Cove then asks you to sign in, or to set a password if you have none.";

/** Why no address can be tried while Whisparr is still trying one. */
export const REGISTRATION_IS_STILL_RUNNING = "Whisparr is still trying an address.";

/** Why there is nothing to try: no address has been typed. */
export const NOTHING_TO_REGISTER = "Enter an address first.";

/** Why there is nothing to copy: the URL field is empty. */
export const NOTHING_TO_COPY = "Enter the webhook URL first.";

/**
 * The standing note, shown while deliveries still carry the webhook secret in the URL.
 *
 * There is no dismiss control. The note goes when the fact goes.
 */
export const LESS_PRIVATE_FORM_NOTE =
  "The webhook secret is in the URL, where proxies can log it. To move it to a header, select Try this address in Options → Import webhook.";

/** Heads the choice of what a replacement file does to a scene Cove already holds. */
export const UPGRADE_TITLE = "When Whisparr replaces a file";

/** The default choice, named for what it leaves behind. */
export const UPGRADE_KEEP_BOTH = "Keep both files";

/** The other choice, under the same rule. */
export const UPGRADE_KEEP_ONLY_THE_NEW_FILE = "Keep only the new file";

/** What the default upgrade behavior does, in the terms the reader sees the result in. */
export const UPGRADE_KEEPS_BOTH_FILES =
  "The scene holds both files and plays the file it played before. If Whisparr deletes the old file, the scene plays the new one.";

/** What the other upgrade behaviour does. */
export const UPGRADE_DROPS_THE_SUPERSEDED_FILE =
  "The scene holds and plays only the new file. If Cove linked the old file, it stays in your library folder.";

/** The label over the choice of which performers Cove lists in Whisparr. */
export const PERFORMERS_TITLE = "Performers in Whisparr";

/** The default performer choice. */
export const PERFORMERS_IN_SCENES_YOU_OWN = "Performers in scenes you own";

/** What the default performer choice does. */
export const PERFORMERS_IN_SCENES_YOU_OWN_CONSEQUENCE =
  "Whisparr lists the performers in a scene you have once Cove links it or Whisparr imports it.";

/** The performer choice that covers the whole catalogue. */
export const PERFORMERS_IN_EVERY_SCENE = "Every performer in their scenes";

/** What that choice does. */
export const PERFORMERS_IN_EVERY_SCENE_CONSEQUENCE =
  "Whisparr lists every performer in the scenes of each studio or performer Cove links, and in each scene Whisparr imports.";

/** The performer choice that keeps Whisparr's own behaviour. */
export const PERFORMERS_LEFT_HIDDEN = "Leave hidden";

/** What that choice does. */
export const PERFORMERS_LEFT_HIDDEN_CONSEQUENCE =
  "Whisparr lists only the performers you add or monitor.";

/** Said once under the performer choices, because it is true of all of them. */
export const PERFORMERS_NOT_MONITORED =
  "Performers that Cove lists are not monitored, so Whisparr downloads nothing for them. If you hide one of them in Whisparr, it stays hidden.";

const PERFORMERS_SUMMARY: Record<PerformersInWhisparr, string> = {
  inScenesYouOwn: "Performers in scenes you own are listed in Whisparr.",
  inEveryScene: "Every performer in their scenes is listed in Whisparr.",
  hiddenByWhisparr: "Performers are left hidden in Whisparr.",
};

/** The closed imports-and-scans row's summary: every stored choice in it. */
export function importsAndScansSummary(
  behavior: UpgradeBehavior,
  linkAfterScan: boolean,
  performers: PerformersInWhisparr,
): string {
  const kept = behavior === "add" ? UPGRADE_KEEP_BOTH : UPGRADE_KEEP_ONLY_THE_NEW_FILE;
  const linked = linkAfterScan
    ? "New files are linked after each scan."
    : "New files are not linked after a scan.";
  return `${kept}. ${linked} ${PERFORMERS_SUMMARY[performers]}`;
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
    ? `That address is Whisparr ${found}. Whisparr Sync needs Whisparr v5. Enter the address of a Whisparr v5 instance.`
    : `That address is ${otherApplication} ${found}. Enter the Whisparr v5 address.`;
}

/** The row holding the instance Cove works against. */
export const CONNECT_TITLE = "Connection";

/** Why the test cannot be started again while the one already asked for is unanswered. */
export const TEST_IS_STILL_RUNNING = "The test is running.";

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
export const CONNECT_ADDRESS_HELPER =
  "Enter the address Cove uses to reach Whisparr, such as http://192.168.1.10:6969."; // NOSONAR

/** What the reader types: the key the instance issued. */
export const CONNECT_API_KEY = "API key";

/** What leaving the key field blank does. */
export const CONNECT_API_KEY_HELPER = "Leave blank to keep the stored key.";

/** Where the key is found, stated while none is stored. */
export const CONNECT_API_KEY_WHERE = "Copy the API key from Whisparr's Settings → General.";

/** Where the key is found, stated in place of the other two once Whisparr refused the key. */
export const CONNECT_API_KEY_REENTER = "Enter the API key from Whisparr's Settings → General.";

/** The disclosure holding the web address, named by the case that needs it. */
export const CONNECT_WEB_ADDRESS_SUMMARY = "My browser opens Whisparr at a different address";

/** What the reader types: where a browser opens Whisparr's own pages. */
export const CONNECT_WEB_ADDRESS = "Whisparr web address";

/** What the web address is for, and what leaving it blank does. */
export const CONNECT_WEB_ADDRESS_HELPER =
  "Links from Cove to Whisparr's pages open this address. Enter it with http:// or https://. Leave blank to use the Whisparr address.";

/** The control that drops the stored key at the next save. */
export const CONNECT_CLEAR_STORED_KEY = "Clear stored key";

/** The control that takes that back, on a draft that would drop the key. */
export const CONNECT_KEEP_STORED_KEY = "Keep stored key";

/** The test control while the test it started is in flight. */
export const CONNECT_TESTING = "Testing…";

/** The same control at rest. */
export const CONNECT_TEST = "Test connection";

/** What the next save does to the key, where the draft drops it. */
export const KEY_WILL_BE_REMOVED_ON_SAVE = "The key is removed when you save.";

/**
 * What the test is working on, said while it runs.
 *
 * @param address the address being tested, as the form holds it
 */
export function connectTestingSentence(address: string): string {
  return `Cove is testing ${address}.`;
}

/** The test itself never ran, which says nothing about the instance. */
export const CONNECT_TEST_DID_NOT_RUN = "Cove could not run the test. Try again.";

/**
 * The instance answered.
 *
 * The version is the instance's own string, unformatted. Reformatting it would report a version no
 * instance runs.
 *
 * @param version the version the instance reported, or null where it reported none
 */
export function connectedSentence(version: string | null): string {
  return version === null ? "Connected to Whisparr." : `Connected to Whisparr ${version}.`;
}

/** The test passed and the save that follows it did not land. */
export const CONNECT_SAVE_FAILED =
  "Whisparr answered, but Cove could not save the connection. Select Connect again.";

/** That a key is held, which says nothing about whether it is valid. Never any part of the key. */
export const KEY_IS_SET = "Key stored";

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
  return `Last successful connection test: ${when}.`;
}

/**
 * When the setup checks on screen last ran. The page does not run them again on its own, so a
 * Whisparr that stopped since still reads as set up until they do.
 *
 * @param when how long ago the checks ran, as the page words an age
 */
export function setupCheckedSentence(when: string): string {
  return `Last checked: ${when}.`;
}

/** The first setup step. */
export const SETUP_STEP_CONNECT = "Connect to Whisparr";

/** The control that takes the first step while no connection is stored. */
export const SETUP_CONNECT = "Connect";

/** The same control while its test and save run. */
export const SETUP_CONNECTING = "Connecting…";

/** The second setup step. */
export const SETUP_STEP_WEBHOOK = "Let Whisparr tell Cove about downloads";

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
// A label that reads as a clause, so it is quoted as the field it names.
export const FIELD_NAME_UPGRADE_BEHAVIOR = `"${UPGRADE_TITLE}"`;

/** @see FIELD_NAME_ADDRESS */
export const FIELD_NAME_LINK_AFTER_SCAN = "linking new files after a scan";

/** @see FIELD_NAME_ADDRESS */
export const FIELD_NAME_PERFORMERS = `"${PERFORMERS_TITLE}"`;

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

/** Why a changed address cannot be saved while the key field is blank. */
export const SAVE_NEEDS_A_KEY_FOR_THIS_ADDRESS =
  "Enter the API key for the new Whisparr address, then save.";

/** What the bar says once a save has landed. */
export const SETTINGS_SAVED = "Settings saved.";

/** A save that did not land, said on the bar that sent it. */
export const SETTINGS_SAVE_FAILED = "Cove could not save the settings. Try again.";

/** The whole page until the stored settings have arrived. */
export const SETTINGS_ARE_BEING_READ = "Cove is reading the settings.";

/** The whole page where the stored settings could not be read. */
export const SETTINGS_COULD_NOT_BE_READ = "Cove could not read the Whisparr Sync settings.";

/** The card holding how much of the library the instance knows about, named at its head. */
export const SYNC_TITLE = "Library sync";

/** What the count control is called before any result exists. */
export const SYNC_COUNT = "Count what would sync";

/** What the count control is called once a result exists. */
export const SYNC_COUNT_AGAIN = "Count again";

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
  return `Whisparr finds scenes only by ${name} ID. Add ${name} IDs to these videos in the Tagger view of Videos. Then select Count again.`;
}

/** The name of the link from the skipped figure to the videos it counts. */
export const SYNC_SHOW_SKIPPED_VIDEOS = "Show these videos";

/**
 * When the figures above were taken.
 *
 * @param when how long ago the count was taken, as the page words an age
 */
export function syncCountedSentence(when: string): string {
  return `Last count: ${when}.`;
}

/** What a finished count found, stated once for a screen reader as the figures appear. */
export function syncCountFinishedSentence(counts: {
  notYetThere: number;
  alreadyThere: number;
  skipped: number;
  source: MetadataSource;
}): string {
  return `Count finished: ${groupThousands(counts.notYetThere)} not yet in Whisparr, ${groupThousands(counts.alreadyThere)} already in Whisparr, ${groupThousands(counts.skipped)} skipped with no ${SOURCE_NAME[counts.source]} ID.`;
}

/** Stands in place of the count's age while the count after the last sync did not finish. */
export const SYNC_COUNTED_BEFORE_LAST_SYNC = "These figures are from before the last sync.";

/** Before any count. */
export const SYNC_NOTHING_COUNTED_YET = "Cove has not counted your library yet.";

/** A count that did not finish, however it failed. */
export const SYNC_COUNT_DID_NOT_FINISH = "Cove could not finish the count. Try again.";

/** The count a sync takes when it ends, when that count did not finish. */
export const SYNC_RECOUNT_DID_NOT_FINISH =
  "The sync finished, but Cove could not count again after it. Select Count again.";

/** Why the count control cannot be pressed while a count is in flight. */
export const SYNC_IS_COUNTING = "Cove is counting what would sync.";

/** What the sync control is called, and the words its confirmation is titled with. */
export const SYNC_LIBRARY = "Sync library to Whisparr";

/** What the sync card offers, stated under its title. */
export const SYNC_REGISTERS_THE_SCENES_YOU_OWN =
  "Add the scenes you have to Whisparr and link your files to them. Whisparr then does not show them as missing.";

/** The monitor choice, made at press time rather than stored. */
export const SYNC_ALSO_MONITOR = "Also monitor your scenes in Whisparr";

/** Why the sync control cannot be pressed before a count exists. */
export const SYNC_NEEDS_A_COUNT_FIRST = "Count what would sync first.";

/**
 * Why there is nothing for the sync control to do.
 *
 * A run adds and then hands files over, so both halves have to be spent before there is nothing
 * left. Naming the add alone left a reader with a half-done library and a control they could not
 * press.
 */
export const SYNC_NOTHING_LEFT_TO_SYNC =
  "Every identified scene in your library is already in Whisparr, with a file.";

/** Why there is nothing for the sync control to do: the count found no identified scene. */
export const SYNC_NOTHING_IDENTIFIED = "Cove found no identified scenes to sync.";

/** Why nothing on the sync side can act while a run is in flight. Points at the progress surface. */
export const SYNC_ALREADY_RUNNING =
  "The library sync is running. Its progress is in Settings → Operations → Jobs.";

/** The last sync job stopped with a status other than completed. */
export const SYNC_DID_NOT_FINISH =
  "The sync did not finish. The reason is in Settings → Operations → Jobs.";

/** Why nothing on the sync side can act while the enqueue itself is in flight. */
export const SYNC_IS_STARTING = "Cove is starting the sync.";

/**
 * When a library run last finished.
 *
 * @param when how long ago it finished, as the page words an age
 */
export function syncLastSyncedSentence(when: string): string {
  return `Last sync: ${when}.`;
}

/**
 * What the last sync changed, in the job's own summary, beside the line that says when it ran.
 *
 * Names no place to read why a scene failed: Cove's job record carries only counts.
 *
 * @param summary the job's summary line, which the server ends with a period
 */
export function syncResultSentence(summary: string): string {
  return `${summary}${summary.endsWith(".") ? "" : "."}`;
}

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
 *
 * @param source the source the count was read in
 */
export function syncSkips(count: number, source: MetadataSource): string {
  return `, skipping ${groupThousands(count)} with no ${SOURCE_NAME[source]} ID`;
}

/** What the monitor choice adds to the run. */
export const SYNC_ALSO_MONITORS_EACH = "Whisparr monitors each one.";

/** What the run does with the monitor choice off. */
export const SYNC_NOTHING_MONITORED_OR_DOWNLOADED = "Nothing is monitored or downloaded.";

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
export const HEALTH_TITLE = "Messages from Whisparr";

/** What the messages are, and that setup does not wait on them. */
export const HEALTH_LEAD =
  "Whisparr reports these about itself. Setup does not need them. Fix them in Whisparr when you want it to find and download scenes.";

/** Where Whisparr lists the same messages. */
export const HEALTH_STATUS_PAGE = "Open Whisparr's System → Status";

/** The health read produced no list. */
export const HEALTH_UNREADABLE = "Cove could not read the messages from Whisparr.";

/** The link beside a message to the page Whisparr names for it, in Whisparr's word. */
export const HEALTH_WIKI = "Wiki";

/** Heads the notice while Renamer is on. */
export const RENAMER_NAMES_YOUR_FILES = "Renamer names your files";

/**
 * Which of Whisparr's settings Cove turned off, each named as Whisparr's own page labels it.
 *
 * @param turnedOff the settings Cove turned off, at least one of them
 */
export function renamingTurnedOff(
  turnedOff: Pick<
    WhisparrRenamingView,
    "renameScenesTurnedOff" | "renameMoviesTurnedOff" | "renameFoldersTurnedOff"
  >,
): string {
  const settings = [
    turnedOff.renameScenesTurnedOff ? "Rename Scenes" : null,
    turnedOff.renameMoviesTurnedOff ? "Rename Movies" : null,
    turnedOff.renameFoldersTurnedOff ? "Automatically Rename Folders and Files" : null,
  ].filter((setting) => setting !== null);
  return `Cove turned off ${listWithAnd(settings)} in Whisparr, so that only Renamer names files.`;
}

/** What a new download is called until Renamer, which may do nothing on its own, renames it. */
export const DOWNLOAD_KEEPS_ITS_RELEASE_NAME =
  "A new download keeps its release name until Renamer renames it.";

export const RENAMING_DISMISS = "Dismiss";

/** Heads the notice once Renamer is off. */
export const RENAMER_IS_OFF = "Renamer is off";

/** What Cove left turned off, and what turning it back on does. */
export const RENAMING_CAN_BE_TURNED_BACK_ON =
  "Cove turned off Whisparr's file renaming while Renamer was on. Turn it back on to give new downloads Whisparr's names.";

export const RENAMING_LEAVE_OFF = "Leave it off";

export const RENAMING_TURN_ON = "Turn on Whisparr's renaming";

/** The settings were turned back on. */
export const RENAMING_IS_ON_AGAIN = "Whisparr's file renaming is on again.";

/** The person left the settings off, so the notice is gone for good. */
export const RENAMING_STAYS_OFF = "Whisparr's file renaming stays off.";

/** Renamer was turned on after the page was read, so neither answer to the offer applies. */

/** Another window already decided, so this one changed nothing. */
export const RENAMING_ALREADY_DECIDED =
  "This was already decided in another window, so nothing was changed. Whisparr's settings show if its file renaming is on.";

/** The notice was dismissed. */
export const RENAMING_DISMISSED = "Notice dismissed.";

export const RENAMER_IS_ON_AGAIN = "Renamer is on again, so Whisparr's file renaming stays off.";

/** For each Whisparr setting Cove can change: the check it fails, and what the card says of it. */
export const SETTING_FIX: Record<
  SetupSetting,
  {
    check: SetupCheckKind;
    reason: SetupFailureReason;
    why: string;
    button: string;
    done: string;
  }
> = {
  renameFolders: {
    check: "renaming",
    reason: "renameFoldersOn",
    why: '"Automatically Rename Folders and Files" is on in Whisparr. It moves linked files out of the folders Cove made for them.',
    button: "Turn it off",
    done: 'Cove turned off "Automatically Rename Folders and Files" in Whisparr.',
  },
  hardLinks: {
    check: "hardLinks",
    reason: "hardLinksOff",
    why: '"Use Hardlinks instead of Copy" is off in Whisparr, so each linked file would take up space twice.',
    button: "Turn it on",
    done: 'Cove turned on "Use Hardlinks instead of Copy" in Whisparr.',
  },
};

/** The dashboard widget's heading, and the name it is offered under. */
export const WIDGET_TITLE = "Whisparr Sync";

/** The widget's value labels. The setup has one only where Cove could not read it. */
export const WIDGET_SETUP = "Setup";

/** @see WIDGET_SETUP */
export const WIDGET_QUEUE = "Queue";

/** @see WIDGET_SETUP */
export const WIDGET_LAST_IMPORT = "Last import";

/** A value before its read answers. */
export const WIDGET_VALUE_PENDING = "…";

/** Under the values until the notice on the settings page is dismissed. */
export const WIDGET_RENAMING_TURNED_OFF =
  "Cove turned off Whisparr's file renaming because Renamer is on.";

/** Heads the widget's notice before Whisparr was ever connected. */
export const WIDGET_NOT_CONNECTED = "Whisparr is not connected";

/** Heads the widget's notice while a setup check fails. */
export const WIDGET_SETUP_NOT_FINISHED = "Whisparr Sync setup is not finished";

/**
 * The line under that heading. The notice's own button opens the settings page, so the line names
 * no path.
 *
 * @param kind the check that failed, or undefined when the failed check is unnamed
 */
export function widgetCheckFailed(kind: SetupCheckKind | undefined): string {
  return kind === undefined
    ? "A setup check failed."
    : `The ${SETUP_CHECK_NAME[kind]} check failed.`;
}

/**
 * The queue's value, in Whisparr's own count of its queue.
 *
 * @param count the number Whisparr's own queue badge shows by default
 */
export function widgetQueueValue(count: number): string {
  if (count === 0) return "Empty";
  if (count === 1) return "1 item";
  return `${groupThousands(count)} items`;
}

/** A value Cove could not read. */
export const WIDGET_NOT_READ = "Could not read";

/** The last import's value before any import reached Cove. */
export const WIDGET_NO_IMPORT = "None yet";

/** Opens this extension's settings page, where each problem is stated and fixed. */
export const WIDGET_OPEN_SETTINGS = "Open settings";
