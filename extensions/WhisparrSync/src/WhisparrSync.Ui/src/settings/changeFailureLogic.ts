import type { SettingChangeOutcome } from "../wire";
import { isPermissionRefusal } from "../common/lib/wireErrors";
import {
  ACTION_DID_NOT_REACH_WHISPARR,
  CHANGE_NEEDS_CONFIGURE_PERMISSION,
  COULD_NOT_REACH_WHISPARR,
  INSTANCE_REFUSED,
} from "../common/ui/copy";

/** Why a request to change a Whisparr setting did not get as far as an answer. */
export function requestFailure(error: unknown): string {
  return isPermissionRefusal(error)
    ? CHANGE_NEEDS_CONFIGURE_PERMISSION
    : ACTION_DID_NOT_REACH_WHISPARR;
}

/** Why Whisparr did not take a change to a setting. */
export const CHANGE_NOT_TAKEN: Record<Exclude<SettingChangeOutcome, "done">, string> = {
  notAnswered: COULD_NOT_REACH_WHISPARR,
  refused: INSTANCE_REFUSED,
};
