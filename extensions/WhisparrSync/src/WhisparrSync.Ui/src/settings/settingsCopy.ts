/** The sentences of the settings page itself, and those that more than one of its folders show. */
import type { SetupCheckKind } from "../wire";
// The e2e specs load this module under Node, which resolves only an explicit extension.
import { SETUP_CHECK_NAME, counted, groupThousands } from "../common/ui/copy.ts";

/** "a", "a and b", "a, b and c". */
export function listWithAnd(items: readonly string[]): string {
  return items.length === 1 ? items[0] : `${items.slice(0, -1).join(", ")} and ${items.at(-1)}`;
}

const SELECT_CHECK_AGAIN_ABOVE = "Select Check again above.";

/**
 * `sentence`, followed by where to try again.
 *
 * @param offered whether the page has a Check again control
 */
export function thenCheckAgain(sentence: string, offered: boolean): string {
  return offered ? `${sentence} ${SELECT_CHECK_AGAIN_ABOVE}` : sentence;
}

/** The instance was asked and its answer could not be read, which is not an answer of no. */
export const FOLDER_PROBE_COULD_NOT_BE_READ =
  "Cove could not read Whisparr's answer about this folder.";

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

export const ROW_CHANGE = "Change";

/** Closes a row's form while it holds no edit. */
export const ROW_CLOSE = "Close";

/** Closes a row's form and drops the edit it holds. */
export const ROW_CANCEL = "Cancel";

/** @param address the address Whisparr was given for Cove, without the webhook's path */
export function webhookReachedSentence(address: string): string {
  return `Whisparr reaches Cove at ${address}.`;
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

export const CONNECT_NEEDS_AN_ADDRESS_FIRST = "Enter the Whisparr address first.";

export const CONNECT_WEB_ADDRESS = "Whisparr web address";

/**
 * The version is the instance's own string, unformatted. Reformatting it would report a version no
 * instance runs.
 *
 * @param version null where the instance reported none
 */
export function connectedTitle(version: string | null): string {
  return version === null ? "Connected to Whisparr" : `Connected to Whisparr ${version}`;
}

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

export const SYNC_LINK_AFTER_SCAN = "Link new files after each Cove scan";

export const SYNC_LINK_AFTER_SCAN_HELPER =
  "Whisparr then shows that you have the scene. Scenes that Whisparr does not have are left out.";

export const JUST_NOW = "just now";

export function minutesAgo(count: number): string {
  return `${String(count)} min ago`;
}

export function hoursAgo(count: number): string {
  return `${counted(count, "hour")} ago`;
}

/**
 * A table rather than the platform locale formatter: a locale-dependent rendering shows the same
 * instant differently in two places and gives a test nothing fixed to assert.
 */
const MONTHS = ["Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec"];

/** @param monthIndex counted from zero, as the platform counts it */
export function dateSentence(day: number, monthIndex: number, year: number): string {
  return `${String(day)} ${MONTHS[monthIndex]} ${String(year)}`;
}

export const WIDGET_TITLE = "Whisparr Sync";

/** The widget shows this label only where Cove could not read the setup. */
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

/** @param count the number Whisparr's own queue badge shows by default */
export function widgetQueueValue(count: number): string {
  if (count === 0) return "Empty";
  if (count === 1) return "1 item";
  return `${groupThousands(count)} items`;
}

export const WIDGET_NOT_READ = "Could not read";

export const WIDGET_NO_IMPORT = "None yet";

export const WIDGET_OPEN_SETTINGS = "Open settings";

/** @param field the field's own label */
export function fullAddressNeeded(field: string): string {
  return `Enter the full ${field}, with http:// or https://.`;
}

const LOOPBACK_ADDRESS = /^https?:\/\/(localhost|127\.\d+\.\d+\.\d+|\[::1\])(?=[:/]|$)/i;

/** The reasons whose sentence names the address, which `connectionFailure` words. */
export type AddressFailureReason = "unreachable" | "notWhisparr";

/**
 * Worded the same for the connection test and for the stored setup check.
 *
 * @param address the address Cove tried
 */
export function connectionFailure(reason: AddressFailureReason, address: string): string {
  switch (reason) {
    case "unreachable":
      return LOOPBACK_ADDRESS.test(address)
        ? `Cove could not reach Whisparr at ${address}. That address is the computer or container Cove runs in. If Whisparr runs in another one, enter its container name or IP address.`
        : `Whisparr did not answer at ${address}. Check that it is running.`;
    case "notWhisparr":
      return `${address} is not the Whisparr API. Check the address and any URL base.`;
  }
}

export const SETUP_TITLE = "Set up Whisparr Sync";
