/** The settings page's specified sentences. */
import type {
  ImportRefusalCause,
  MetadataSource,
  RegistrationRefusalKind,
  SetupCheckKind,
  SetupFailureReason,
  SetupSetting,
  WhisparrRenamingView,
} from "../wire";
// The e2e specs load this module under Node, which resolves only an explicit extension.
import {
  CHANGE_DID_NOT_FINISH,
  SETUP_CHECK_NAME,
  SOURCE_NAME,
  counted,
  groupThousands,
  OPENS_IN_A_NEW_TAB,
  KEY_REFUSED,
} from "../common/ui/copy.ts";

/** "a", "a and b", "a, b and c". */
function listWithAnd(items: readonly string[]): string {
  return items.length === 1 ? items[0] : `${items.slice(0, -1).join(", ")} and ${items.at(-1)}`;
}

export const IMPORT_THESE_FILES = "Cove did not import these files from Whisparr";

/** Heads the card when it lists no file by name. */
export const IMPORT_SOME_FILES = "Cove did not import some files from Whisparr";

export const IMPORT_FIX_THEN_TRY_AGAIN =
  "Fix the reason, then select Try again. Nothing is downloaded.";

/** Clears every listed file and the count of the files not listed. Nothing is imported. */
export const IMPORT_DISMISS = "Dismiss all";

export const IMPORT_IS_BEING_CLEARED = "Cove is clearing the list.";

export const IMPORT_DISMISS_CONFIRM = "Cove stops listing these files. No file is deleted.";

export const IMPORT_TRYING_AGAIN = "Trying again";

/** The import ran again for this file and refused it again. Its group's heading says why. */
export const IMPORT_TRIED_AGAIN_REFUSED = "Cove tried again and could not import this file.";

/** The import ran again and was held: Cove has no metadata server for Whisparr's source. */
export const IMPORT_TRIED_AGAIN_HELD =
  "Cove needs a metadata server to import this file. Add one in Settings → Data Sources & Data → Metadata Servers.";

export const IMPORT_NOT_FINISHED = "Cove could not finish this. Try again.";

export const IMPORT_CANNOT_TRY_AGAIN = "Cove cannot try this file again.";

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
  whisparrRootFoldersNotRead: {
    heading: "Cove could not read Whisparr's root folders",
    nextStep: "Check that Whisparr is running.",
  },
  noLibraryFolders: {
    heading: "Cove had no library path",
    nextStep: "Add one in Settings → Library → Paths & Storage.",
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

function fileNameIn(path: string): string {
  return path.split(/[\\/]/).at(-1) ?? path;
}

/** @param path the file Try again brought into the library, as Whisparr spells it */
export function importedFile(path: string): string {
  return `${fileNameIn(path)} is in your Cove library.`;
}

/** @param path the file Try again was pressed for after the list lost it, as Whisparr spells it */
export function importNoLongerListed(path: string): string {
  return `Cove did not try ${fileNameIn(path)} again. It is no longer listed here.`;
}

/** @param besideAList whether the card also lists files by name */
export function importFilesNotListed(besideAList: boolean): string {
  return `${besideAList ? "More" : "These"} files are not listed here. A scan in Settings → Operations → Scan & Generate adds files that are in a library path and that Cove does not have yet.`;
}

const SELECT_CHECK_AGAIN_ABOVE = "Select Check again above.";

/**
 * `sentence`, followed by where to try again.
 *
 * @param offered whether the page has a Check again control
 */
function thenCheckAgain(sentence: string, offered: boolean): string {
  return offered ? `${sentence} ${SELECT_CHECK_AGAIN_ABOVE}` : sentence;
}

export const FOLDER_AGREEMENT_TITLE = "Library paths that need a path in Whisparr";

export const FOLDER_AGREEMENT_READING = "Cove is reading the library paths.";

export const FOLDER_AGREEMENT_UNREADABLE = "Cove could not read the library paths.";

export const LIBRARY_PATHS_SHOW = "Show";

export const LIBRARY_PATHS_HIDE = "Hide";

export const LIBRARY_PATHS_LEAD =
  "The same folder can have a different path in Cove and in Whisparr. Changing a path here moves no files.";

export const LIBRARY_PATHS_IN_COVE = "Path in Cove";

/** Names each of the two paths of a folder where the page is too narrow for columns. */
export const LIBRARY_PATHS_COVE = "Cove";

export const LIBRARY_PATHS_WHISPARR = "Whisparr";

export const LIBRARY_PATHS_SET_BY_YOU = "Set by you";

export const LIBRARY_PATHS_NO_LONGER_IN_COVE = "No longer a Cove library path";

export const LIBRARY_PATHS_NOT_FOUND = "Not found, no path needed";

export const LIBRARY_PATHS_NO_VIDEO = "No scanned video, no path needed";

export function libraryPathNotRead(checkAgainOffered: boolean): string {
  return thenCheckAgain("Cove could not read this path.", checkAgainOffered);
}

export const LIBRARY_PATHS_ONLY_IF_USED = "Set a path only if Whisparr uses this folder.";

export const LIBRARY_PATHS_NONE_IN_COVE =
  "Cove has no library path. Add one in Settings → Library → Paths & Storage.";

/** Whisparr has none of the library paths, which a setup check reports as failed. */
export const LIBRARY_PATHS_NONE_FOUND = "None found in Whisparr. Finish the setup above.";

export function libraryPathsNeedAPath(count: number): string {
  return count === 1 ? "1 needs a path" : `${String(count)} need a path`;
}

export function libraryPathsNeedAVideo(count: number): string {
  return count === 1 ? "1 needs a scanned video" : `${String(count)} need a scanned video`;
}

export function libraryPathsNotRead(
  count: number,
  total: number,
  checkAgainOffered: boolean,
): string {
  if (total === 1) return libraryPathNotRead(checkAgainOffered);
  return thenCheckAgain(
    `Cove could not read ${String(count)} of ${String(total)} paths.`,
    checkAgainOffered,
  );
}

/**
 * How many library paths Whisparr has, where none of the others needs one.
 *
 * @param found at least one
 */
export function libraryPathsFound(found: number, total: number): string {
  if (found === total) return total === 1 ? "Found in Whisparr" : "All found in Whisparr";
  const others = total - found === 1 ? "The other needs no path." : "The others need no path.";
  return `${String(found)} of ${String(total)} found in Whisparr. ${others}`;
}

export const FOLDER_AGREEMENT_PATH = "Path in Whisparr";

export const FOLDER_AGREEMENT_PATH_PLACEHOLDER = "For example /videos";

export const FOLDER_AGREEMENT_NO_PATH = "Enter a path first.";

export const FOLDER_AGREEMENT_SAME_PATH = "The path is not changed.";

export const FOLDER_AGREEMENT_SAVE = "Save";

export const FOLDER_AGREEMENT_WITHDRAW = "Remove this path";

export const FOLDER_AGREEMENT_AFTER_WITHDRAW = "Cove then looks for the path itself.";

export const FOLDER_AGREEMENT_SAVE_IS_RUNNING = "Cove is checking this path with Whisparr.";

export const FOLDER_AGREEMENT_NEEDS_A_PATH = "Needs a path";

/** Nothing under the folder can be asked about, so no stated path would change anything. */
export const FOLDER_AGREEMENT_NOTHING_TO_SETTLE = "Needs a scanned video";

/** No candidate path held a file of the size the library holds. */
export const FOLDER_NOTHING_RESOLVED =
  "Cove did not find this folder in Whisparr. Enter its path so that Cove can link these files.";

/** Several candidates held one, so which of them the folder means was not settled. */
export const FOLDER_MORE_THAN_ONE_RESOLVED =
  "Cove found this folder at more than one path in Whisparr. Enter the right one.";

export function folderNeedsAVideo(checkAgainOffered: boolean): string {
  const add = "Add one video to this folder and scan the library.";
  return checkAgainOffered ? `${add} Then select Check again above.` : add;
}

/** The instance was asked and its answer could not be read, which is not an answer of no. */
export const FOLDER_PROBE_COULD_NOT_BE_READ =
  "Cove could not read Whisparr's answer about this folder.";

export const FOLDER_UNDER_NO_LIBRARY_ROOT =
  "This folder is not in a Cove library path. Add it in Settings → Library → Paths & Storage, or remove it from Whisparr's root folders.";

export const FOLDER_SAVE_STORED =
  "Path saved. To use it for scenes already in Whisparr, run Library sync below.";

export const FOLDER_SAVE_REMOVED = "Path removed.";

export const FOLDER_SAVE_NOT_A_LIBRARY_ROOT =
  "That folder is not a Cove library path. Nothing was saved.";

export const FOLDER_SAVE_NOT_CONFIGURED =
  "Whisparr is not connected. Cove could not check the path.";

/** No answer to the save came back. Cove can still have stored the path. */
export const FOLDER_SAVE_DID_NOT_REACH = "Cove could not save that path. Try again.";

export function folderNotAtPath(path: string): string {
  return `Whisparr does not have this folder's files at ${path}. Check the path and save again.`;
}

export function folderAgreementTriedSummary(count: number): string {
  return `Paths Cove tried (${String(count)})`;
}

export function folderAgreementTriedSentence(tried: readonly string[]): string {
  if (tried.length === 0) {
    return "Cove had no path to ask Whisparr about.";
  }
  return `Cove asked Whisparr about ${listWithAnd(tried)}.`;
}

export const STATUS_TITLE = "Status";

export const SETTINGS_TITLE = "Settings";

export const QUALITY_PROFILE_TITLE = "Quality profile";

export const QUALITY_PROFILE_HELPER =
  "Cove adds studios, performers and scenes with this profile. Those already in Whisparr do not change.";

export function defaultChoice(name: string): string {
  return `${name} (default)`;
}

/** Stands for the default while Whisparr's profiles are not known. */
export const DEFAULT_CHOICE = "Default";

/** Stands for the choice where Whisparr has no profile. */
export const NO_CHOICE = "None";

export function goneFromWhisparr(name: string): string {
  return `${name} - no longer in Whisparr`;
}

export function qualityProfilesNotRead(checkAgainOffered: boolean): string {
  return thenCheckAgain("Cove could not read Whisparr's quality profiles.", checkAgainOffered);
}

/** The profiles belong to the stored Whisparr, so none of them suits another one. */
export const SAVE_THE_ADDRESS_FIRST = "Save the new Whisparr address first.";

export const QUALITY_PROFILE_IS_GONE =
  "Choose another profile. Until then, Cove adds nothing to Whisparr.";

export const CONNECT_TITLE = "Connection";

export const CONNECT_ROW_TITLE = "Whisparr address and API key";

export const WEBHOOK_SECTION_TITLE = "Import webhook";

/** What the control of one library path is named for. The row itself shows the path alone. */
export function libraryPathName(root: string): string {
  return `Library path ${root}`;
}

export const ROW_CHANGE = "Change";

/** Closes a row's form while it holds no edit. */
export const ROW_CLOSE = "Close";

/** Closes a row's form and drops the edit it holds. */
export const ROW_CANCEL = "Cancel";

export const WEBHOOK_STEP_BODY =
  "When Whisparr finishes a download, it tells Cove. Cove then adds the file to your library.";

export const WEBHOOK_CONNECT = "Connect Whisparr to Cove";

export const WEBHOOK_CONNECTING = "Connecting";

export const WEBHOOK_TRYING = "Whisparr is trying the addresses this computer has.";

/**
 * The webhook is registered at this address.
 *
 * @param address the address Whisparr was given for Cove, without the webhook's path
 */
export function webhookReachedSentence(address: string): string {
  return `Whisparr reaches Cove at ${address}.`;
}

export const WEBHOOK_UNREACHED = "Whisparr could not reach Cove at these addresses:";

/**
 * One address Whisparr could not reach.
 *
 * @param reason "the connection was refused", "no answer", or Whisparr's own words
 */
export function unreachedLine(address: string, reason: string): string {
  return `${address} - ${reason}`;
}

export const WEBHOOK_ADDRESS = "Address Whisparr can reach Cove at";

export const WEBHOOK_ADDRESS_PLACEHOLDER = "http://192.168.1.10:5073"; // NOSONAR

export const WEBHOOK_ADDRESS_HELPER =
  "Whisparr calls this address when a download finishes. Use the address of the computer Cove runs on, with Cove's port.";

export const WEBHOOK_TRY = "Try this address";

export const WEBHOOK_BY_HAND_TITLE = "Add the webhook in Whisparr yourself";

/** The full webhook URL to paste into Whisparr, in Whisparr's own field name. */
export const WEBHOOK_URL = "Webhook URL";

export const WEBHOOK_COPY = "Copy URL";

/**
 * How to add the webhook in Whisparr by hand, in Whisparr's own field names. The secret goes in a
 * header rather than the address, where proxies can log it.
 */
export const WEBHOOK_BY_HAND =
  'Add a Webhook connection in Whisparr\'s Settings → Connect. Paste the URL into "Webhook URL". Add this header under "Headers".';

/** Stands where the webhook secret would be. The secret is shown only where it cannot be copied. */
export const WEBHOOK_SECRET_MASK = "••••••••";

export const WEBHOOK_COPY_SECRET = "Copy header value";

export const WEBHOOK_STATUS_NOT_READ =
  "Cove could not read the webhook status. Select Check again.";

export const WEBHOOK_ADDRESS_COPIED = "Copied.";

export const WEBHOOK_CLIPBOARD_NOT_REACHED =
  "Cove could not copy. Select the URL and copy it yourself.";

export const WEBHOOK_SECRET_CLIPBOARD_NOT_REACHED =
  "Cove could not copy. Select the value and copy it yourself.";

/** Nothing was sent to Whisparr. */
export const WEBHOOK_REGISTRATION_FAILED = "Cove could not register the webhook. Try again.";

/** What stopped a registration, where no words of Whisparr's own belong to it. */
export const WEBHOOK_NOT_REGISTERED: Record<Exclude<RegistrationRefusalKind, "refused">, string> = {
  notFinished: CHANGE_DID_NOT_FINISH,
  notConfirmed: "Whisparr accepted the webhook, but Cove could not confirm it. Try again.",
  notKept: "Whisparr accepted the webhook, but did not keep it. Try again.",
  notSent: WEBHOOK_REGISTRATION_FAILED,
  noWebhookOffered:
    "Whisparr does not offer a Webhook connection. Check Whisparr's Settings → Connect.",
  nameInUse:
    'Whisparr already has a connection named "Cove Whisparr Sync". Remove it in Whisparr\'s Settings → Connect, then try again.',
};

/**
 * Whisparr answered and declined.
 *
 * @param said Whisparr's own words, or null where it gave none
 * @param keepsEarlierWebhook whether the webhook it had goes on delivering
 */
export function webhookRefusedSentence(said: string | null, keepsEarlierWebhook: boolean): string {
  const refused = keepsEarlierWebhook
    ? "Whisparr refused the webhook and keeps the one it already has."
    : "Whisparr refused the webhook.";
  return said === null
    ? `${refused} The reason is in Whisparr's System → Log Files.`
    : `${refused} Whisparr said: ${said}`;
}

/**
 * The callback status before Cove has looked.
 *
 * Never merged with the not-registered sentence below. "Not looked yet" and "not there" send a
 * reader somewhere different.
 */
export const CALLBACK_NOT_CHECKED_YET = "Cove has not checked the import webhook yet.";

export const CALLBACK_NOT_REGISTERED = "Whisparr does not have Cove's import webhook.";

export const CALLBACK_REGISTERED_WITH_NO_EVENTS = "No import yet.";

/**
 * Registered, and when the last import arrived through it. Whisparr's own test of the address is
 * not an import and does not count.
 *
 * @param when how long ago it arrived, as the page words an age
 */
export function callbackLastImportSentence(when: string): string {
  return `Last import: ${when}.`;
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

export const REGISTRATION_IS_STILL_RUNNING = "Whisparr is still trying an address.";

export const NOTHING_TO_REGISTER = "Enter an address first.";

export const NOTHING_TO_COPY = "Enter the webhook URL first.";

/**
 * The standing note, shown while deliveries still carry the webhook secret in the URL.
 *
 * There is no dismiss control. The note goes when the fact goes.
 */
export const LESS_PRIVATE_FORM_NOTE =
  "The webhook secret is in the URL, where proxies can log it. To move it to a header, select Try this address in Connection → Import webhook.";

export const UPGRADE_TITLE = "When Whisparr replaces a file";

export const UPGRADE_KEEP_BOTH = "Keep both files";

export const UPGRADE_KEEP_ONLY_THE_NEW_FILE = "Keep only the new file";

export const UPGRADE_KEEPS_BOTH_FILES =
  "The scene plays the old file. If Whisparr deletes it, the scene plays the new one.";

export const UPGRADE_DROPS_THE_SUPERSEDED_FILE =
  "The scene plays the new file. An old file that Cove linked stays in your library folder.";

export const PERFORMERS_TITLE = "Performers shown in Whisparr";

export const PERFORMERS_HELPER =
  "Showing a performer downloads nothing. If you hide one that Cove showed, it stays hidden.";

export const PERFORMERS_IN_SCENES_YOU_HAVE = "Performers in scenes you have";

/** When Cove shows one, because saving the choice shows nobody by itself. */
export const PERFORMERS_IN_SCENES_YOU_HAVE_CONSEQUENCE =
  "Shown once Cove links the scene or Whisparr imports it.";

export const PERFORMERS_IN_EVERY_SCENE =
  "Every performer in the scenes of linked studios and performers";

export const PERFORMERS_IN_EVERY_SCENE_CONSEQUENCE = "Also in scenes you do not have.";

export const PERFORMERS_LEFT_HIDDEN = "Only performers you add yourself";

export const PERFORMERS_LEFT_HIDDEN_CONSEQUENCE = "Performers already shown stay shown.";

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

export const TEST_IS_STILL_RUNNING = "The test is running.";

export const CONNECT_NEEDS_AN_ADDRESS_FIRST = "Enter the Whisparr address first.";

/**
 * Why a typed address cannot be tested on its own. A stored key cannot be sent back out, so a test
 * of an address that is not the stored one needs a key typed beside it.
 */
export const CONNECT_NEEDS_A_KEY_FOR_THIS_ADDRESS =
  "Enter the Whisparr API key to test this address.";

export const CONNECT_ADDRESS = "Whisparr address";

export const CONNECT_ADDRESS_HELPER =
  "The address Cove uses to reach Whisparr, such as http://192.168.1.10:6969."; // NOSONAR

/** Names no example, because the stored address in the field is one. */
export const CONNECT_STORED_ADDRESS_HELPER = "The address Cove uses to reach Whisparr.";

export const CONNECT_API_KEY = "API key";

export const CONNECT_API_KEY_HELPER = "Leave blank to keep the stored key.";

/** Stated once the address is edited, because the stored key belongs to the stored address. */
export const CONNECT_API_KEY_FOR_NEW_ADDRESS = "A new address needs the API key again.";

export const CONNECT_API_KEY_WHERE = "Copy the API key from Whisparr's Settings → General.";

export const CONNECT_API_KEY_REENTER = "Enter the API key from Whisparr's Settings → General.";

export const CONNECT_WEB_ADDRESS_SUMMARY = "My browser opens Whisparr at a different address";

export const CONNECT_WEB_ADDRESS = "Whisparr web address";

export const CONNECT_WEB_ADDRESS_HELPER =
  "Links from Cove to Whisparr's pages open this address. Enter it with http:// or https://. Leave blank to use the Whisparr address.";

/** The control that drops the stored key at the next save. */
export const CONNECT_CLEAR_STORED_KEY = "Clear stored key";

export const CONNECT_KEEP_STORED_KEY = "Keep stored key";

export const CONNECT_TESTING = "Testing…";

export const CONNECT_TEST = "Test connection";

export const KEY_WILL_BE_REMOVED_ON_SAVE = "The key is removed when you save.";

export function connectTestingSentence(address: string): string {
  return `Cove is testing ${address}.`;
}

/** The test itself never ran, which says nothing about the instance. */
export const CONNECT_TEST_DID_NOT_RUN = "Cove could not run the test. Try again.";

/**
 * Heads the status card.
 *
 * The version is the instance's own string, unformatted. Reformatting it would report a version no
 * instance runs.
 *
 * @param version the version the instance reported, or null where it reported none
 */
export function connectedTitle(version: string | null): string {
  return version === null ? "Connected to Whisparr" : `Connected to Whisparr ${version}`;
}

export function connectedSentence(version: string | null): string {
  return `${connectedTitle(version)}.`;
}

export const CONNECT_SAVE_FAILED =
  "Whisparr answered, but Cove could not save the connection. Select Connect again.";

/** That a key is held, which says nothing about whether it is valid. Never any part of the key. */
export const KEY_IS_SET = "Key stored";

/**
 * Which instance Cove works with, beside the finished connection step.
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

export const SETUP_STEP_CONNECT = "Connect to Whisparr";

export const SETUP_CONNECT = "Connect";

export const SETUP_CONNECTING = "Connecting…";

export const SETUP_STEP_WEBHOOK = "Let Whisparr tell Cove about downloads";

export const SETUP_STEP_CHECKS = "Check folders and Whisparr settings";

/** Read out on a done step in place of its number. */
export const SETUP_STEP_DONE = "Done";

export const UNSAVED_CHANGES = "Unsaved changes";

/** What the save bar calls each field, as its own control does, in the order it names them. */
export const UNSAVED_FIELD_NAME = {
  address: "the Whisparr address",
  apiKey: "the API key",
  webAddress: "the Whisparr web address",
  qualityProfile: "the quality profile",
  // A label that reads as a clause is quoted.
  upgradeBehavior: `"${UPGRADE_TITLE}"`,
  linkAfterScan: "linking new files after a scan",
  performersInWhisparr: `"${PERFORMERS_TITLE}"`,
};

export function unsavedFieldsSentence(names: readonly string[]): string {
  const list = listWithAnd(names);
  return `${list.charAt(0).toUpperCase()}${list.slice(1)} ${
    names.length === 1 ? "is" : "are"
  } not saved yet.`;
}

export const SAVE_NEEDS_A_KEY_FOR_THIS_ADDRESS =
  "Enter the API key for the new Whisparr address, then save.";

export const SETTINGS_SAVED = "Settings saved.";

/** What a save left out, because it was chosen from the profiles of the Whisparr stored before. */
export const QUALITY_PROFILE_NOT_SAVED =
  "The quality profile was not saved, because the Whisparr address changed. Choose it again.";

export const SETTINGS_SAVE_FAILED = "Cove could not save the settings. Try again.";

export const SETTINGS_ARE_BEING_READ = "Cove is reading the settings.";

export const SETTINGS_COULD_NOT_BE_READ = "Cove could not read the Whisparr Sync settings.";

export const SYNC_TITLE = "Library sync";

export const SYNC_COUNT = "Count what would sync";

export const SYNC_COUNT_AGAIN = "Count again";

/** The three figures, each naming its own noun so no number has a plural to disagree with. */
export const SYNC_NOT_YET_IN_WHISPARR = "Not yet in Whisparr";

export const SYNC_ALREADY_IN_WHISPARR = "Already in Whisparr";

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

export function syncSkippedReason(source: MetadataSource): string {
  const name = SOURCE_NAME[source];
  return `Whisparr finds scenes only by ${name} ID. Add ${name} IDs to these videos in the Tagger view of Videos. Then select Count again.`;
}

export const SYNC_SHOW_SKIPPED_VIDEOS = "Show these videos";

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

export const SYNC_COUNT_DID_NOT_FINISH = "Cove could not finish the count. Try again.";

/** The count a sync takes when it ends, when that count did not finish. */
export const SYNC_RECOUNT_DID_NOT_FINISH =
  "Cove could not count again after the sync. Select Count again.";

export const SYNC_IS_COUNTING = "Cove is counting what would sync.";

export const SYNC_LIBRARY = "Sync library to Whisparr";

export const SYNC_REGISTERS_THE_SCENES_YOU_OWN =
  "Adds the scenes you have to Whisparr and links your files to them, so Whisparr does not show them as missing.";

/** The monitor choice, made at press time rather than stored. */
export const SYNC_ALSO_MONITOR = "Also monitor your scenes in Whisparr";

/**
 * A run adds scenes and then links files, so there is nothing left only once both are done.
 */
export const SYNC_NOTHING_LEFT_TO_SYNC =
  "Every identified scene in your library is already in Whisparr, with a file.";

export const SYNC_NOTHING_IDENTIFIED = "Cove found no identified scenes to sync.";

export const SYNC_ALREADY_RUNNING =
  "The sync is running. Its progress is in Settings → Operations → Jobs.";

export const SYNC_IS_STARTING = "Cove is starting the sync.";

export function syncLastSyncedSentence(when: string): string {
  return `Last sync: ${when}.`;
}

/**
 * How the last sync ended, in the job's own words, beside the line that says when it ran.
 *
 * Names no place to read why a scene failed: Cove's job record carries only counts.
 *
 * @param line the job's summary, or its error where it wrote no summary
 */
export function syncResultSentence(line: string): string {
  return `${line}${line.endsWith(".") ? "" : "."}`;
}

/**
 * What the confirmation covers: the scenes the run adds, and the ones already in Whisparr that it
 * links files to. A side with nothing in it is left out.
 */
export function syncOffersScenes(adds: number, alreadyThere: number): string {
  if (adds === 0 && alreadyThere === 0) return "Adds no scenes to Whisparr";
  if (adds === 0)
    return `Links your files to the ${counted(alreadyThere, "scene")} already in Whisparr`;
  const added = `Adds ${counted(adds, "new scene")} to Whisparr`;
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

export const SYNC_ALSO_MONITORS_EACH = "Whisparr monitors each one.";

export const SYNC_NOTHING_MONITORED_OR_DOWNLOADED = "Nothing is monitored or downloaded.";

export const SYNC_LINK_AFTER_SCAN = "Link new files after each Cove scan";

export const SYNC_LINK_AFTER_SCAN_HELPER =
  "Whisparr then shows that you have the scene. Scenes that Whisparr does not have are left out.";

export const SYNC_MONITORED_MAY_UPGRADE = "Whisparr may then download better copies of them.";

export const JUST_NOW = "just now";

/** An age in minutes, which reads "min" whatever the count. */
export function minutesAgo(count: number): string {
  return `${String(count)} min ago`;
}

export function hoursAgo(count: number): string {
  return `${counted(count, "hour")} ago`;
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

export function healthSummary(count: number): string {
  return `Whisparr reports ${counted(count, "message")}`;
}

/**
 * What the messages are. One can name Cove's own webhook and one can need no fix, so this names no
 * place to fix them.
 */
export const HEALTH_LEAD = "Whisparr reports these about itself. Setup does not need them.";

export const HEALTH_STATUS_PAGE = "Open Whisparr's System → Status";

export const HEALTH_UNREADABLE = "Cove could not read the messages from Whisparr.";

export const HEALTH_WIKI = "Wiki";

/** Leads to the library sync while none has ever run. Followed by the link below and a period. */
export const NEXT_STEP = "Next:";

export const NEXT_STEP_SYNC = "add the scenes you have to Whisparr";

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

export const RENAMER_IS_OFF = "Renamer is off";

export const RENAMING_CAN_BE_TURNED_BACK_ON =
  "Cove turned off Whisparr's file renaming while Renamer was on. Turn it back on to give new downloads Whisparr's names.";

export const RENAMING_LEAVE_OFF = "Leave it off";

export const RENAMING_TURN_ON = "Turn on Whisparr's renaming";

export const RENAMING_IS_ON_AGAIN = "Whisparr's file renaming is on again.";

export const RENAMING_STAYS_OFF = "Whisparr's file renaming stays off.";

export const RENAMING_ALREADY_DECIDED =
  "This was already decided in another window, so nothing was changed. Whisparr's settings show if its file renaming is on.";

export const RENAMING_DISMISSED = "Notice dismissed.";

/** Renamer was turned on after the page was read, so neither answer to the offer applies. */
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

export const WIDGET_QUEUE = "Queue";

export const WIDGET_LAST_IMPORT = "Last import";

export const WIDGET_VALUE_PENDING = "…";

export const WIDGET_RENAMING_TURNED_OFF =
  "Cove turned off Whisparr's file renaming because Renamer is on.";

export const WIDGET_NOT_CONNECTED = "Whisparr is not connected";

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

export const WIDGET_NOT_READ = "Could not read";

export const WIDGET_NO_IMPORT = "None yet";

export const WIDGET_OPEN_SETTINGS = "Open settings";

/** The name of the Wiki link beside one Whisparr health message, unique per message. */
export function wikiLinkName(message: string): string {
  return `Wiki: ${message} ${OPENS_IN_A_NEW_TAB}`;
}

/**
 * An address field holds no scheme Cove can send a request over.
 *
 * @param field the field's own label
 */
export function fullAddressNeeded(field: string): string {
  return `Enter the full ${field}, with http:// or https://.`;
}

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

export const SETUP_WARNING = "Warning";

export const SETUP_FAILED = "Failed";

export function setupPassedChecks(count: number, when: string): string {
  return `${counted(count, "check")} passed ${when}`;
}

export const SETUP_TITLE = "Set up Whisparr Sync";

/** Heads the setup card when the connection of a finished setup fails. */
export const SETUP_STOPPED = "Whisparr Sync has stopped";

export const SETUP_CHECK_AGAIN = "Check again";

export const SETUP_COULD_NOT_BE_READ =
  "Cove could not check the Whisparr Sync setup. Select Check again.";

export const SETUP_CHECK_AGAIN_FAILED =
  "Cove could not run the checks again. This is the last result.";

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
