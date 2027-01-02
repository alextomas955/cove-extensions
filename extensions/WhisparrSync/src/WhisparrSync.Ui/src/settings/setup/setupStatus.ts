import type { MetadataSource, SetupCheckItem } from "../../wire";
import type { SetupState } from "../../common/lib/setupState";
import type { AsyncRegionState } from "../../common/ui/asyncRead";
import { connectionFailure, FOLDER_PROBE_COULD_NOT_BE_READ } from "../settingsCopy";
import {
  metadataServerMissing,
  SETUP_COULD_NOT_BE_READ,
  SETUP_FAILURE,
  SETUP_ROOT_AWAITS_A_SCANNED_VIDEO,
  SETUP_ROOT_IS_LEFT_OUT,
  SETUP_ROOT_IS_NOT_ON_DISK,
  SETUP_ROOT_NEEDS_A_STATED_PATH,
  unavailableUntilCheckPasses,
} from "./setupCopy";

export type StepState = "done" | "current" | "upcoming";

export interface SetupProgress {
  readonly connect: StepState;
  readonly webhook: StepState;
  readonly checks: StepState;
  /** Failures first, without the checks of the first two steps. */
  readonly outstanding: readonly SetupCheckItem[];
  /** False for a check that has not run yet. */
  readonly currentFailed: boolean;
}

/**
 * A step is current only once the step before it is done. A check that warns counts as done, as it
 * does in the server's ready rule.
 *
 * @param items none while no connection is stored
 */
export function setupSteps(items: readonly SetupCheckItem[]): SetupProgress {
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

/** What a first setup has not added yet is the next thing to do and not a fault. */
export function isDrawnAsFailed(item: SetupCheckItem): boolean {
  return (
    item.state === "failed" && item.reason !== "notRegistered" && item.reason !== "noRootFolders"
  );
}

function settled(item: SetupCheckItem): boolean {
  return item.state === "passed" || item.state === "warning";
}

function after(previous: StepState, done: boolean): StepState {
  if (previous !== "done") return "upcoming";
  return done ? "done" : "current";
}

/** @param source null where Cove did not read which one Whisparr uses */
export function sentenceFor(
  item: SetupCheckItem,
  address: string,
  source: MetadataSource | null,
): string | null {
  if (item.reason === null) return null;
  if (item.reason === "unreachable" || item.reason === "notWhisparr") {
    return connectionFailure(item.reason, address);
  }
  if (item.reason === "noMetadataServer" && source !== null) return metadataServerMissing(source);
  if (item.agreement === null) return SETUP_FAILURE[item.reason];
  if (item.agreement === "noFileToProbeWith") return SETUP_ROOT_AWAITS_A_SCANNED_VIDEO;
  if (item.agreement === "noFileOnDisk") return SETUP_ROOT_IS_NOT_ON_DISK;
  // No path is asked for until Whisparr's answer can be read, which Check again asks for.
  if (item.agreement === "probeCouldNotBeRead") return FOLDER_PROBE_COULD_NOT_BE_READ;
  if (item.state === "warning") return SETUP_ROOT_IS_LEFT_OUT;
  // The folder prompt under the checks states why Cove could not work the path out.
  return SETUP_ROOT_NEEDS_A_STATED_PATH;
}

/** The page lists the checks and has Check again, so these sentences name no way to it. */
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

/** Registering the import webhook needs only this, because it is how the webhook check passes. */
export function connectionBlockReason(setup: SetupState): string | null {
  return setup.kind === "failed" && setup.check !== "connection" ? null : setupBlockReason(setup);
}

export function needsAStatedPath(items: readonly SetupCheckItem[]): boolean {
  return items.some(
    (item) =>
      item.state === "failed" &&
      item.agreement !== null &&
      item.agreement !== "probeCouldNotBeRead",
  );
}

/** The connection and webhook steps each test through a control of their own. */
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
