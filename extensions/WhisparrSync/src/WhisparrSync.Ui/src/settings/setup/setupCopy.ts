import type { MetadataSource, SetupCheckKind, SetupFailureReason, SetupSetting } from "../../wire";
// The e2e specs load this module under Node, which resolves only an explicit extension.
import {
  KEY_REFUSED,
  OPENS_IN_A_NEW_TAB,
  SETUP_CHECK_NAME,
  SOURCE_NAME,
  WHISPARR_TOO_OLD,
  counted,
} from "../../common/ui/copy.ts";
import type { AddressFailureReason } from "../settingsCopy.ts";

export const STATUS_TITLE = "Status";

/** @param version null where no test has read one */
export function connectedInstanceSentence(version: string | null, address: string): string {
  return version === null ? `Whisparr at ${address}.` : `Whisparr ${version} at ${address}.`;
}

/** Only a test of the connection moves this time. */
export function lastReachableSentence(when: string): string {
  return `Last successful connection test: ${when}.`;
}

export const SETUP_STEP_CONNECT = "Connect to Whisparr";

export const SETUP_STEP_WEBHOOK = "Let Whisparr tell Cove about downloads";

export const SETUP_STEP_CHECKS = "Check folders and Whisparr settings";

/** Read out on a done step in place of its number. */
export const SETUP_STEP_DONE = "Done";

export function healthSummary(count: number): string {
  return `Whisparr reports ${counted(count, "message")}`;
}

/**
 * A message can name Cove's own webhook, and one can need no fix, so this names no place to fix
 * them.
 */
export const HEALTH_LEAD = "These messages do not affect the setup.";

export const HEALTH_STATUS_PAGE = "Open Whisparr's System → Status";

export const HEALTH_UNREADABLE = "Cove could not read the messages from Whisparr.";

export const HEALTH_WIKI = "Wiki";

export const NEXT_STEP = "Next:";

export const NEXT_STEP_SYNC = "add the scenes you have to Whisparr";

export const SETTING_FIX: Record<
  SetupSetting,
  {
    check: SetupCheckKind;
    reason: OtherFailureReason;
    why: string;
    button: string;
    done: string;
  }
> = {
  renameFolders: {
    check: "renaming",
    reason: "renameFoldersOn",
    why: '"Automatically Rename Folders and Files" is on in Whisparr. It moves your files to other folders.',
    button: "Turn it off",
    done: 'Cove turned off "Automatically Rename Folders and Files" in Whisparr.',
  },
  sceneFolders: {
    check: "sceneFolders",
    reason: "sceneFoldersNotShared",
    why: '"Scene Folder Format" in Whisparr ends with a folder named for a scene or its date. If you delete a scene and its files in Whisparr, your other videos in that folder are deleted too.',
    button: "Use one folder per studio",
    done: 'Cove set "Scene Folder Format" in Whisparr to one folder per studio. If "Standard Scene Format" had no date and no scene ID, Cove added the date to it.',
  },
  hardLinks: {
    check: "hardLinks",
    reason: "hardLinksOff",
    why: '"Use Hardlinks instead of Copy" is off in Whisparr, so a download takes up twice the space while its torrent seeds.',
    button: "Turn it on",
    done: 'Cove turned on "Use Hardlinks instead of Copy" in Whisparr.',
  },
  titleSearch: {
    check: "titleSearch",
    reason: "titleSearchOff",
    why: 'Whisparr does not search by title. If your searches find nothing, turn on "Search Title Only". It adds one search per scene on each indexer.',
    // Shown beside the hard links button at times, so it needs a name of its own.
    button: "Search by title too",
    done: 'Cove turned on "Search Title Only" in Whisparr.',
  },
};

/** Unique per message, because a page can show several of these links. */
export function wikiLinkName(message: string): string {
  return `Wiki: ${message} ${OPENS_IN_A_NEW_TAB}`;
}

type OtherFailureReason = Exclude<SetupFailureReason, AddressFailureReason>;

/** Shown beside Check again, so no sentence asks for a fresh check. */
export const SETUP_FAILURE: Record<OtherFailureReason, string> = {
  notConfigured: "Enter Whisparr's address and API key.",
  keyRejected: `${KEY_REFUSED} Copy the API key from Whisparr's Settings → General.`,
  versionNotManaged: "That address is not Whisparr v5. Enter the Whisparr v5 address.",
  versionTooOld: WHISPARR_TOO_OLD,
  sourceUnread: `Finish the first-time setup in Whisparr and select ${SOURCE_NAME.stashDb} or ${SOURCE_NAME.thePornDb}.`,
  rootsUnreadable: "Cove could not read Whisparr's root folders.",
  noRootFolders: "Add a root folder in Whisparr's Settings → Media Management.",
  rootNotInCoveLibrary:
    "Add this folder in Settings → Library → Paths & Storage, or remove it from Whisparr's root folders.",
  renameFoldersOn:
    'Select "Show Advanced" and turn off "Automatically Rename Folders and Files" in Whisparr\'s Settings → Media Management. It moves your files to other folders.',
  renameFoldersUnreadable:
    'Cove could not read Whisparr\'s "Automatically Rename Folders and Files" setting.',
  renamingOn:
    'Renamer and Whisparr both rename files. Turn off "Rename Scenes" and "Rename Movies" in Whisparr\'s Settings → Media Management.',
  renamingUnreadable: "Renamer is on, and Cove could not read whether Whisparr renames files too.",
  sceneFoldersNotShared:
    'Set "Scene Folder Format" in Whisparr\'s Settings → Media Management to one folder per studio, for example "scenes/{Studio CleanTitle}". Otherwise, if you delete a scene and its files in Whisparr, your other videos in its folder are deleted too. If Whisparr refuses the change, add {Release Date} to "Standard Scene Format". Whisparr shows that setting only while "Rename Scenes" is on.',
  sceneFoldersUnreadable: 'Cove could not read Whisparr\'s "Scene Folder Format" setting.',
  hardLinksOff:
    'Turn on "Use Hardlinks instead of Copy" in Whisparr\'s Settings → Media Management. Without it, a download takes up twice the space while its torrent seeds.',
  hardLinksUnreadable: 'Cove could not read Whisparr\'s "Use Hardlinks instead of Copy" setting.',
  notRegistered: "Whisparr does not have Cove's import webhook yet.",
  registrationUnreadable: "Cove could not read Whisparr's connections.",
  noMetadataServer:
    "Imports wait until you add a metadata server in Settings → Data Sources & Data → Metadata Servers. The endpoint is https://stashdb.org/graphql for StashDB, or https://theporndb.net/graphql for ThePornDB.",
  monitorNewItemsOff:
    'Turn on "Monitor New Items" in Whisparr\'s Settings → General so that Whisparr downloads new scenes.',
  monitorNewItemsUnreadable: 'Cove could not read Whisparr\'s "Monitor New Items" setting.',
  titleSearchOff:
    'Whisparr does not search by title. If your searches find nothing, select "Show Advanced" and turn on "Search Title Only" in Whisparr\'s Settings → Indexers.',
  titleSearchUnreadable: "Cove could not read whether Whisparr searches by title.",
};

const SOURCE_ENDPOINT: Record<MetadataSource, string> = {
  stashDb: "https://stashdb.org/graphql",
  thePornDb: "https://theporndb.net/graphql",
};

/** The check also warns about a server without a key. */
export function metadataServerMissing(source: MetadataSource): string {
  return `Imports wait until you add ${SOURCE_NAME[source]} with its API key in Settings → Data Sources & Data → Metadata Servers. The endpoint is ${SOURCE_ENDPOINT[source]}.`;
}

/** The folder prompt under the check lists the library path, so a stated path can settle it. */
export const SETUP_ROOT_NEEDS_A_STATED_PATH =
  "Cove does not know which of its library paths this is. Enter the missing path below. If this is a folder inside a library path, add it as a library path of its own in Settings → Library → Paths & Storage, and scan one video in it.";

/**
 * Cove cannot ask Whisparr about a library path with no scanned video, and refuses a stated path
 * for the same reason.
 */
export const SETUP_ROOT_AWAITS_A_SCANNED_VIDEO =
  "Cove needs one scanned video to find this folder. See Library paths below.";

export const SETUP_ROOT_IS_NOT_ON_DISK =
  "Cove does not know which of its library paths this is, because it cannot find the newest videos of one of them on disk. See Library paths below.";

/** Beside a root folder that works, so nothing waits for this one. */
export const SETUP_ROOT_IS_LEFT_OUT =
  "Cove does not know which of its library paths this is, and adds nothing to it. If it is one of them, enter its path in Whisparr under Library paths below.";

export const SETUP_WARNING = "Warning";

export const SETUP_FAILED = "Failed";

export function setupPassedChecks(count: number, when: string): string {
  return `${counted(count, "check")} passed ${when}`;
}

export const SETUP_STOPPED = "Whisparr Sync has stopped";

export const SETUP_CHECK_AGAIN = "Check again";

export const SETUP_COULD_NOT_BE_READ =
  "Cove could not check the Whisparr Sync setup. Select Check again.";

export const SETUP_CHECK_AGAIN_FAILED =
  "Cove could not run the checks again. This is the last result.";

/**
 * The page lists the check itself, so this names no way to it.
 *
 * @param kind undefined where the answer named no check
 */
export function unavailableUntilCheckPasses(kind: SetupCheckKind | undefined): string {
  return kind === undefined
    ? "Unavailable until every setup check passes."
    : `Unavailable until the ${SETUP_CHECK_NAME[kind]} check passes.`;
}
