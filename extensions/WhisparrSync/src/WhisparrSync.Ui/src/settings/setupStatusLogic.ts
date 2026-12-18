/**
 * Pure rules for the setup card: which step a reading puts the person on, what each check says to
 * change, and where in Whisparr a setting is changed.
 *
 * Relative imports only, so this module runs with no environment.
 */
import type { SetupCheckItem, SetupFailureReason } from "../wire";
import {
  SETUP_FAILURE,
  SETUP_ROOT_AWAITS_A_SCANNED_VIDEO,
  SETUP_ROOT_NEEDS_A_STATED_PATH,
} from "../common/ui/copy";

export type StepState = "done" | "current" | "upcoming";

export interface SetupSteps {
  readonly connect: StepState;
  readonly webhook: StepState;
  readonly checks: StepState;
  /**
   * The checks the third step lists: those that fail or warn, other than the first two steps',
   * failures first.
   */
  readonly outstanding: readonly SetupCheckItem[];
  /** How many steps are not done. */
  readonly left: number;
}

/**
 * The three setup steps a reading puts the person on: connect, register the import webhook, then
 * every other check. A step is current only once the step before it is done, so a step after the
 * current one reads as upcoming whatever its own checks say. A check that warns counts as done, as
 * it does in the server's ready rule.
 *
 * @param items the reading's checks, or none while no connection is stored
 */
export function setupSteps(items: readonly SetupCheckItem[]): SetupSteps {
  const connected = items.some((item) => item.kind === "connection" && settled(item));
  const registered = items.some((item) => item.kind === "callback" && settled(item));
  const rest = items.filter((item) => item.kind !== "connection" && item.kind !== "callback");

  const connect = after("done", connected);
  const webhook = after(connect, registered);
  const checks = after(webhook, rest.every(settled));
  return {
    connect,
    webhook,
    checks,
    outstanding: [
      ...rest.filter((item) => item.state === "failed"),
      ...rest.filter((item) => item.state === "warning"),
    ],
    left: [connect, webhook, checks].filter((state) => state !== "done").length,
  };
}

function settled(item: SetupCheckItem): boolean {
  return item.state === "passed" || item.state === "warning";
}

function after(previous: StepState, done: boolean): StepState {
  if (previous !== "done") return "upcoming";
  return done ? "done" : "current";
}

/** What a failed or warning check says to change. */
export function sentenceFor(item: SetupCheckItem): string | null {
  if (item.reason === null) return null;
  if (item.agreement === null) return SETUP_FAILURE[item.reason];
  // The folder prompt under the checks states why Cove could not work the path out.
  return item.agreement === "noFileToProbeWith"
    ? SETUP_ROOT_AWAITS_A_SCANNED_VIDEO
    : SETUP_ROOT_NEEDS_A_STATED_PATH;
}

/** Whether a failed root folder check is settled by stating where Whisparr holds a library folder. */
export function needsAStatedPath(items: readonly SetupCheckItem[]): boolean {
  return items.some(
    (item) =>
      item.state === "failed" && item.agreement !== null && item.agreement !== "noFileToProbeWith",
  );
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
