import type { SettingChangeOutcome } from "../wire";
import type { FailedPress, Press } from "../common/lib/pressLogic";
import {
  CHANGE_DID_NOT_FINISH,
  COULD_NOT_REACH_WHISPARR,
  INSTANCE_REFUSED,
  PRESS_WAS_REFUSED,
} from "../common/ui/copy";

/** Whether the last press ended without an answer. */
export function hasFailed<TSent>(press: Press<TSent, unknown>): press is FailedPress<TSent> {
  return press.kind === "unanswered" || press.kind === "refused";
}

/** Why a request from the settings page did not get as far as an answer. */
export function requestFailure(press: FailedPress<unknown>): string {
  return press.kind === "refused" && press.by !== "setup"
    ? PRESS_WAS_REFUSED[press.by]
    : CHANGE_DID_NOT_FINISH;
}

/** Why Whisparr did not take a change to a setting. */
export const CHANGE_NOT_TAKEN: Record<Exclude<SettingChangeOutcome, "done">, string> = {
  notAnswered: COULD_NOT_REACH_WHISPARR,
  refused: INSTANCE_REFUSED,
};
