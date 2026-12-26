import type { SettingChangeOutcome } from "../wire";
import type { Press } from "../common/lib/pressLogic";
import {
  ACTION_DID_NOT_REACH_WHISPARR,
  CHANGE_NEEDS_CONFIGURE_PERMISSION,
  COULD_NOT_REACH_WHISPARR,
  INSTANCE_REFUSED,
} from "../common/ui/copy";

type FailedPress<TSent> = Extract<
  Press<TSent, unknown>,
  { readonly kind: "unanswered" | "refused" }
>;

/** Whether the last press ended without an answer. */
export function hasFailed<TSent>(press: Press<TSent, unknown>): press is FailedPress<TSent> {
  return press.kind === "unanswered" || press.kind === "refused";
}

/** Why a request to change a Whisparr setting did not get as far as an answer. */
export function requestFailure(press: FailedPress<unknown>): string {
  return press.kind === "refused" && press.by === "permission"
    ? CHANGE_NEEDS_CONFIGURE_PERMISSION
    : ACTION_DID_NOT_REACH_WHISPARR;
}

/** Why Whisparr did not take a change to a setting. */
export const CHANGE_NOT_TAKEN: Record<Exclude<SettingChangeOutcome, "done">, string> = {
  notAnswered: COULD_NOT_REACH_WHISPARR,
  refused: INSTANCE_REFUSED,
};
