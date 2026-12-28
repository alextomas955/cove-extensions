import type { SettingChangeOutcome } from "../wire";
import type { FailedPress, Press } from "../common/lib/pressLogic";
import {
  CHANGE_DID_NOT_FINISH,
  COULD_NOT_REACH_WHISPARR,
  INSTANCE_REFUSED,
  PRESS_WAS_REFUSED,
} from "../common/ui/copy";

export function hasFailed<TSent>(press: Press<TSent, unknown>): press is FailedPress<TSent> {
  return press.kind === "unanswered" || press.kind === "refused";
}

export function requestFailure(press: FailedPress<unknown>): string {
  return press.kind === "refused" && press.by !== "setup"
    ? PRESS_WAS_REFUSED[press.by]
    : CHANGE_DID_NOT_FINISH;
}

export const CHANGE_NOT_TAKEN: Record<Exclude<SettingChangeOutcome, "done">, string> = {
  notAnswered: COULD_NOT_REACH_WHISPARR,
  refused: INSTANCE_REFUSED,
};
