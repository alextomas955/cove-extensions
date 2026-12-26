/**
 * Pure rules for the setup card: which step a reading puts the person on, what each check says to
 * change, and where in Whisparr a setting is changed.
 *
 * Relative imports only, so this module runs with no environment.
 */
import type { SetupCheckItem } from "../wire";
import type { SetupState } from "../common/lib/setupLogic";
import {
  connectionFailure,
  fullAddressNeeded,
  SETUP_COULD_NOT_BE_READ,
  SETUP_FAILURE,
  SETUP_ROOT_AWAITS_A_SCANNED_VIDEO,
  SETUP_ROOT_NEEDS_A_STATED_PATH,
  unavailableUntilCheckPasses,
} from "../common/ui/copy";
import type { AsyncRegionState } from "../common/ui/asyncRegionLogic";
import { CONNECT_WEB_ADDRESS, FOLDER_PROBE_COULD_NOT_BE_READ } from "./settingsCopy";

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
  /** Whether a check of the current step failed, rather than having not run yet. */
  readonly currentFailed: boolean;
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
  const failed = (step: readonly SetupCheckItem[]) => step.some(isDrawnAsFailed);
  let currentFailed = false;
  if (connect === "current")
    currentFailed = failed(items.filter((item) => item.kind === "connection"));
  else if (webhook === "current")
    currentFailed = failed(items.filter((item) => item.kind === "callback"));
  else if (checks === "current") currentFailed = failed(rest);
  return {
    connect,
    webhook,
    checks,
    outstanding: [
      ...rest.filter((item) => item.state === "failed"),
      ...rest.filter((item) => item.state === "warning"),
    ],
    currentFailed,
  };
}

/**
 * Whether a check is drawn as a failure on its step. What a first setup has not added yet is the
 * next thing to do, not a fault, so it is drawn as a plain instruction: a webhook or a root folder
 * Whisparr does not have, or a library path with no scanned video for Cove to check a root folder
 * against.
 */
export function isDrawnAsFailed(item: SetupCheckItem): boolean {
  return (
    item.state === "failed" &&
    item.reason !== "notRegistered" &&
    item.reason !== "noRootFolders" &&
    item.agreement !== "noFileToProbeWith"
  );
}

function settled(item: SetupCheckItem): boolean {
  return item.state === "passed" || item.state === "warning";
}

function after(previous: StepState, done: boolean): StepState {
  if (previous !== "done") return "upcoming";
  return done ? "done" : "current";
}

/**
 * What a failed or warning check says to change.
 *
 * @param address the stored Whisparr address, which a connection failure names as the connection
 *   test does
 */
export function sentenceFor(item: SetupCheckItem, address: string): string | null {
  if (item.reason === null) return null;
  if (
    item.reason === "unreachable" ||
    item.reason === "keyRejected" ||
    item.reason === "notWhisparr"
  ) {
    return connectionFailure(item.reason, address);
  }
  if (item.agreement === null) return SETUP_FAILURE[item.reason];
  if (item.agreement === "noFileToProbeWith") return SETUP_ROOT_AWAITS_A_SCANNED_VIDEO;
  // No path is asked for until Whisparr's answer can be read, which Check again asks for.
  if (item.agreement === "probeCouldNotBeRead") return FOLDER_PROBE_COULD_NOT_BE_READ;
  // The folder prompt under the checks states why Cove could not work the path out.
  return SETUP_ROOT_NEEDS_A_STATED_PATH;
}

/**
 * Why a control of the settings page that changes Whisparr is unavailable, or null. The page lists
 * the checks and has Check again, so its sentences name no way to it.
 */
export function setupBlockReason(setup: SetupState): string | null {
  switch (setup.kind) {
    case "unread":
      return SETUP_COULD_NOT_BE_READ;
    case "failed":
      return unavailableUntilCheckPasses(setup.check);
    default:
      return setup.sentence;
  }
}

/**
 * Why a control that only needs Whisparr to answer is unavailable, or null. Registering the import
 * webhook is one: it is how the webhook check comes to pass.
 */
export function connectionBlockReason(setup: SetupState): string | null {
  return setup.kind === "failed" && setup.check !== "connection" ? null : setupBlockReason(setup);
}

/** Whether a failed root folder check is settled by stating where Whisparr holds a library folder. */
export function needsAStatedPath(items: readonly SetupCheckItem[]): boolean {
  return items.some(
    (item) =>
      item.state === "failed" &&
      item.agreement !== null &&
      item.agreement !== "noFileToProbeWith" &&
      item.agreement !== "probeCouldNotBeRead",
  );
}

/**
 * Whether the setup card offers Check again, so that a sentence elsewhere on the page can send the
 * reader to it. The connection and webhook steps each test through a control of their own.
 *
 * @param region the read of the setup, as the card draws it
 * @param refused whether Cove refused that read for want of a permission
 */
export function offersCheckAgain(
  region: AsyncRegionState,
  items: readonly SetupCheckItem[],
  refused: boolean,
): boolean {
  if (refused) return false;
  return region.status === "content"
    ? setupSteps(items).webhook === "done"
    : region.status === "failed";
}

/**
 * Where a browser opens Whisparr: the web address, or the connection address while the web address
 * is blank. A web address with no http scheme counts as blank, as the server's own links read it.
 */
export function whisparrBase(webAddress: string, address: string): string {
  return /^https?:\/\//i.test(webAddress.trim()) ? webAddress.trim() : address;
}

/**
 * Whether the Whisparr address is a bare name, such as a container's, which only the other
 * containers on its network resolve.
 */
export function isBareName(address: string): boolean {
  const host = /^https?:\/\/([^/:?#]+)/i.exec(address.trim())?.[1] ?? "";
  return /^[^.[]+$/.test(host) && host.toLowerCase() !== "localhost";
}

/**
 * What a typed web address needs before a browser can open it, or null where it is blank or has an
 * http scheme.
 */
export function webAddressRefusal(webAddress: string): string | null {
  return webAddress.trim() === "" || /^https?:\/\//i.test(webAddress.trim())
    ? null
    : fullAddressNeeded(CONNECT_WEB_ADDRESS);
}
