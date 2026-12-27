/** The sentences of the setup card. */
import type { SetupCheckKind, SetupFailureReason, SetupSetting } from "../../wire";
// The e2e specs load this module under Node, which resolves only an explicit extension.
import {
  KEY_REFUSED,
  OPENS_IN_A_NEW_TAB,
  SETUP_CHECK_NAME,
  SOURCE_NAME,
  counted,
} from "../../common/ui/copy.ts";
import type { AddressFailureReason } from "../settingsCopy.ts";

export const STATUS_TITLE = "Status";

/** @param version the instance's own version string, or null where no test has read one */
export function connectedInstanceSentence(version: string | null, address: string): string {
  return version === null ? `Whisparr at ${address}.` : `Whisparr ${version} at ${address}.`;
}

/**
 * Other requests to Whisparr do not move this time, so the sentence names the test.
 *
 * @param when how long ago it answered, as the page words an age
 */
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

/** For each Whisparr setting Cove can change: the check it fails, and what the card says of it. */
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

/** Unique per message, because a page can show several of these links. */
export function wikiLinkName(message: string): string {
  return `Wiki: ${message} ${OPENS_IN_A_NEW_TAB}`;
}

type OtherFailureReason = Exclude<SetupFailureReason, AddressFailureReason>;

/**
 * What to change, for each other reason a setup check fails or warns, in one line. Total by type, so
 * a reason added to the wire enum fails this build. Stated on the settings page beside Check again,
 * so no sentence asks for a fresh check.
 */
export const SETUP_FAILURE: Record<OtherFailureReason, string> = {
  notConfigured: "Enter Whisparr's address and API key.",
  keyRejected: `${KEY_REFUSED} Copy the API key from Whisparr's Settings → General.`,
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
