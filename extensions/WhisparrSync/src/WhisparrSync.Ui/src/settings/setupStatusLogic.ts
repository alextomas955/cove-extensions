/**
 * Pure rules for the setup status card: what each check says under its name, which repair the card
 * draws, and where in Whisparr a setting is changed.
 *
 * Relative imports only, so this module runs with no environment.
 */
import type { SetupCheckItem, SetupFailureReason } from "../wire";
import {
  SETUP_FAILURE,
  SETUP_ROOT_AWAITS_A_SCANNED_VIDEO,
  SETUP_ROOT_NEEDS_A_STATED_PATH,
} from "../common/ui/copy";
import { REFUSAL_SENTENCES } from "./folderAgreementLogic";

/** What a failed or warning check says to change. */
export function sentenceFor(item: SetupCheckItem): string | null {
  if (item.reason === null) return null;
  if (item.agreement === null) return SETUP_FAILURE[item.reason];
  if (item.agreement === "noFileToProbeWith") return SETUP_ROOT_AWAITS_A_SCANNED_VIDEO;
  return [SETUP_ROOT_NEEDS_A_STATED_PATH, REFUSAL_SENTENCES[item.agreement]].join(" ");
}

/** Whether a failed root folder check is settled by stating where Whisparr holds a library folder. */
export function needsAStatedPath(items: readonly SetupCheckItem[]): boolean {
  return items.some(
    (item) =>
      item.state === "failed" && item.agreement !== null && item.agreement !== "noFileToProbeWith",
  );
}

/** Whether the webhook check fails for the one reason registering it settles. */
export function needsRegistering(items: readonly SetupCheckItem[]): boolean {
  return items.some((item) => item.reason === "notRegistered");
}

// The routes Whisparr's own settings menu links to, for each reason a setting there explains.
const WHISPARR_SETTINGS_PAGE: Partial<Record<SetupFailureReason, string>> = {
  keyRejected: "general",
  noRootFolders: "mediamanagement",
  renamingOn: "mediamanagement",
  hardLinksOff: "mediamanagement",
  monitorNewItemsOff: "general",
};

/**
 * The page in Whisparr that holds the setting behind `reason`, or null where no setting there does.
 *
 * @param webAddress where a browser opens Whisparr, which counts as blank without an http scheme,
 *   as the server's own links to Whisparr read it
 * @param address where Cove reaches Whisparr, used while the web address is blank
 */
export function whisparrSettingsHref(
  reason: SetupFailureReason | null,
  webAddress: string,
  address: string,
): string | null {
  const page = reason === null ? undefined : WHISPARR_SETTINGS_PAGE[reason];
  if (page === undefined) return null;
  const base = /^https?:\/\//i.test(webAddress.trim()) ? webAddress.trim() : address;
  return `${base.endsWith("/") ? base.slice(0, -1) : base}/settings/${page}`;
}
