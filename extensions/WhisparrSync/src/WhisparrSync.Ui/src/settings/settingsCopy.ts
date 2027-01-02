import type { MetadataSource, SetupCheckKind } from "../wire";
// The e2e specs load this module under Node, which resolves only an explicit extension.
import {
  SETUP_CHECK_NAME,
  SOURCE_NAME,
  counted,
  groupThousands,
  listWithAnd,
} from "../common/ui/copy.ts";
import { SYNC_TITLE } from "./syncing/syncCopy.ts";

const SELECT_CHECK_AGAIN_ABOVE = "Select Check again above.";

export function thenCheckAgain(sentence: string, offered: boolean): string {
  return offered ? `${sentence} ${SELECT_CHECK_AGAIN_ABOVE}` : sentence;
}

/** Whisparr's answer could not be read, which is not an answer of no. */
export const FOLDER_PROBE_COULD_NOT_BE_READ =
  "Cove could not read Whisparr's answer about this folder.";

export const SETTINGS_TITLE = "Settings";

export const QUALITY_PROFILE_TITLE = "Quality profile";

export const QUALITY_PROFILE_HELPER =
  "Used for everything Cove adds to Whisparr. What is already there keeps its profile.";

export function defaultChoice(name: string): string {
  return `${name} (default)`;
}

export const DEFAULT_CHOICE = "Default";

export const NO_CHOICE = "None";

export function goneFromWhisparr(name: string): string {
  return `${name} - no longer in Whisparr`;
}

export function qualityProfilesNotRead(checkAgainOffered: boolean): string {
  return thenCheckAgain("Cove could not read Whisparr's quality profiles.", checkAgainOffered);
}

/** The profiles belong to the stored Whisparr. */
export const SAVE_THE_ADDRESS_FIRST = "Save the new Whisparr address first.";

export const QUALITY_PROFILE_IS_GONE =
  "Choose another profile. Until then, Cove adds nothing to Whisparr.";

export const CONNECT_TITLE = "Connection";

export const CONNECT_ROW_TITLE = "Whisparr address and API key";

export const WEBHOOK_SECTION_TITLE = "Import webhook";

export const ROW_CHANGE = "Change";

export const ROW_CLOSE = "Close";

export const ROW_CANCEL = "Cancel";

export function webhookReachedSentence(address: string): string {
  return `Whisparr reaches Cove at ${address}.`;
}

/**
 * Whisparr checks a webhook by posting to it. A Cove with sign-in off can read that call as coming
 * from outside its own machine. It then turns sign-in on and keeps it on. That depends on the
 * address, on where the call comes from and on Cove's trusted-host list, so this only warns.
 */
export const REGISTRATION_WOULD_LOCK_COVE_DOWN =
  "Connecting Whisparr to Cove can turn on Cove's sign-in. Cove then asks you to sign in, or to set a password if you have none.";

export const UPGRADE_TITLE = "When Whisparr replaces a file";

export const UPGRADE_HELPER =
  'Whisparr deletes the old file, even if you added it yourself. You cannot get it back unless "Recycling Bin" is set in Whisparr.';

export const UPGRADE_KEEP_OTHERS = "Keep other files of the scene";

export const UPGRADE_KEEP_ONLY_THE_NEW_FILE = "Keep only the new file";

export const UPGRADE_OTHERS_STAY = "They stay on the scene beside the new file.";

export const UPGRADE_OTHERS_LEAVE = "Cove takes other files off the scene. They stay on disk.";

export const DELETED_TITLE = "When you delete a file in Cove";

export const DELETED_HELPER = "Only if it was the last file of the scene in Cove.";

export const DELETED_UNMONITOR = "Unmonitor the scene";

export const DELETED_UNMONITOR_CONSEQUENCE =
  'Whisparr does not download it again. "Monitor all scenes" on a studio or performer can monitor it again.';

export const DELETED_EXCLUDE = "Exclude it";

export const DELETED_EXCLUDE_CONSEQUENCE =
  "Whisparr does not add or download it until you remove the exclusion.";

export const DELETED_KEEP_MONITORED = "Leave it monitored";

export const DELETED_KEEP_MONITORED_CONSEQUENCE = "Whisparr can download it again.";

export const NEW_VIDEO_TITLE = "When a new video gets its ID";

/** @param source null where Cove did not read which one Whisparr uses */
export function newVideoHelp(source: MetadataSource | null): string {
  const once = source === null ? "" : `, once the video has a ${SOURCE_NAME[source]} ID`;
  return `Only for files added after you turn this on${once}. For older files, use ${SYNC_TITLE}. Nothing is downloaded.`;
}

export const NEW_VIDEO_DO_NOTHING = "Do nothing";

export const NEW_VIDEO_DO_NOTHING_CONSEQUENCE = "Whisparr does not know that you have the file.";

export const NEW_VIDEO_LINK = "Tell Whisparr, but do not add the scene";

export const NEW_VIDEO_LINK_CONSEQUENCE =
  "If Whisparr does not have the scene, the video is skipped.";

export const NEW_VIDEO_ADD_AND_LINK = "Tell Whisparr, and add the scene";

export const NEW_VIDEO_ADD_AND_LINK_CONSEQUENCE =
  "If Whisparr does not have the scene, Cove adds it unmonitored, unless you excluded it.";

export const PERFORMERS_TITLE = "Performers shown in Whisparr";

export const PERFORMERS_HELPER =
  "Showing a performer does not download anything. If you hide one that Cove showed, it stays hidden.";

export const PERFORMERS_IN_SCENES_YOU_HAVE = "Performers in scenes you have";

/** Saving the choice shows no performer by itself. */
export const PERFORMERS_IN_SCENES_YOU_HAVE_CONSEQUENCE =
  "Shown once Cove links the scene or Whisparr imports it.";

export const PERFORMERS_IN_EVERY_SCENE =
  "Every performer in the scenes of linked studios and performers";

export const PERFORMERS_IN_EVERY_SCENE_CONSEQUENCE = "Also in scenes you do not have.";

export const PERFORMERS_LEFT_HIDDEN = "Only performers you add yourself";

export const PERFORMERS_LEFT_HIDDEN_CONSEQUENCE = "Performers already shown stay shown.";

export const CONNECT_NEEDS_AN_ADDRESS_FIRST = "Enter the Whisparr address first.";

export const CONNECT_WEB_ADDRESS = "Whisparr web address";

/**
 * The version is Whisparr's own string, unformatted.
 *
 * @param version null where Whisparr reported none
 */
export function connectedTitle(version: string | null): string {
  return version === null ? "Connected to Whisparr" : `Connected to Whisparr ${version}`;
}

export const UNSAVED_CHANGES = "Unsaved changes";

/** In the order the save bar names them. */
export const UNSAVED_FIELD_NAME = {
  address: "the Whisparr address",
  apiKey: "the API key",
  webAddress: "the Whisparr web address",
  qualityProfile: "the quality profile",
  // A label that reads as a clause is quoted.
  newVideoBehavior: `"${NEW_VIDEO_TITLE}"`,
  upgradeBehavior: `"${UPGRADE_TITLE}"`,
  deletedFileBehavior: `"${DELETED_TITLE}"`,
  performersInWhisparr: `"${PERFORMERS_TITLE}"`,
};

/** Drawn under `UNSAVED_CHANGES`, which says what the names are. */
export function unsavedFieldNames(names: readonly string[]): string {
  const list = listWithAnd(names);
  return `${list.charAt(0).toUpperCase()}${list.slice(1)}`;
}

export const SAVE_NEEDS_A_KEY_FOR_THIS_ADDRESS =
  "Enter the API key for the new Whisparr address, then save.";

export const SETTINGS_SAVED = "Settings saved.";

export const QUALITY_PROFILE_NOT_SAVED =
  "The quality profile was not saved, because the Whisparr address changed. Choose it again.";

export const SETTINGS_SAVE_FAILED = "Cove could not save the settings. Try again.";

export const BACK_TO_SETTINGS = "Back to Whisparr Sync";

export const SETTINGS_ARE_BEING_READ = "Loading the settings.";

export const SETTINGS_COULD_NOT_BE_READ = "Cove could not read the Whisparr Sync settings.";

export const JUST_NOW = "just now";

export function minutesAgo(count: number): string {
  return `${String(count)} min ago`;
}

export function hoursAgo(count: number): string {
  return `${counted(count, "hour")} ago`;
}

export const WIDGET_TITLE = "Whisparr Sync";

export const WIDGET_SETUP = "Setup";

export const WIDGET_QUEUE = "Queue";

export const WIDGET_LAST_IMPORT = "Last import";

export const WIDGET_VALUE_PENDING = "…";

export const WIDGET_RENAMING_TURNED_OFF =
  "Cove turned off Whisparr's file renaming because Renamer is on.";

export const WIDGET_NOT_CONNECTED = "Whisparr is not connected";

export const WIDGET_SETUP_NOT_FINISHED = "Whisparr Sync setup is not finished";

/** @param kind the check that failed, or undefined when it is unnamed */
export function widgetCheckFailed(kind: SetupCheckKind | undefined): string {
  return kind === undefined
    ? "A setup check failed."
    : `The ${SETUP_CHECK_NAME[kind]} check failed.`;
}

/** @param count the number Whisparr's own queue badge shows by default */
export function widgetQueueValue(count: number): string {
  if (count === 0) return "Empty";
  if (count === 1) return "1 item";
  return `${groupThousands(count)} items`;
}

export const WIDGET_NOT_READ = "Could not read";

export const WIDGET_NO_IMPORT = "None yet";

export const WIDGET_OPEN_SETTINGS = "Open settings";

/** The names Whisparr's own menu gives them. */
export const WIDGET_WHISPARR_PAGES = {
  queue: "Queue",
  wanted: "Wanted",
  calendar: "Calendar",
} as const;

export function openPageInWhisparr(page: string): string {
  return `Open ${page} in Whisparr`;
}

export function fullAddressNeeded(field: string): string {
  return `Enter the full ${field}, with http:// or https://.`;
}

const LOOPBACK_ADDRESS = /^https?:\/\/(localhost|127\.\d+\.\d+\.\d+|\[::1\])(?=[:/]|$)/i;

/** A host name with no dot, such as a container's. */
export const BARE_HOST = /^[^.[]+$/;

export type AddressFailureReason = "unreachable" | "notWhisparr";

export function connectionFailure(reason: AddressFailureReason, address: string): string {
  switch (reason) {
    case "unreachable": {
      const unreached = `Cove could not reach Whisparr at ${address}.`;
      if (LOOPBACK_ADDRESS.test(address)) {
        return `${unreached} That address is the computer or container Cove runs in. If Whisparr runs in another one, enter its container name or IP address.`;
      }
      const check = `${unreached} Check the address, and that Whisparr is running.`;
      const [, host = ""] = /^(?:https?:\/\/)?([^/:?#]+)/i.exec(address.trim()) ?? [];
      return BARE_HOST.test(host)
        ? `${check} A container name works only if both containers are on the same Docker network.`
        : check;
    }
    case "notWhisparr":
      return `${address} is not the Whisparr API. Check the address and any URL base.`;
  }
}

export const SETUP_TITLE = "Set up Whisparr Sync";

/** Cove's own name for this result of its Research. */
export const LINK_IN_QUESTION = "Link in question";
