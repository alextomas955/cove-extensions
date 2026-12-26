/**
 * What the setup checks say of a control that changes Whisparr. The server refuses the same requests
 * until every check passes, so a control that offered one would only be refused.
 */
import type { SetupCheckKind, SetupCheckView, SetupFailureReason } from "../../wire";
import {
  SETUP_COULD_NOT_BE_READ_ELSEWHERE,
  SETUP_IS_BEING_CHECKED,
  SETUP_NEEDS_VIDEOS_VIEW,
  setupIncompleteReason,
} from "../ui/copy";
import { isPermissionRefusal } from "./wireErrors";

/**
 * Every state but `ready` holds the sentence a control states as the reason it is unavailable.
 * `notPermitted` is a read that Cove refused for want of a permission, which reading again needs too.
 */
export type SetupState =
  | {
      readonly kind: "ready";
      readonly sentence: null;
      /** How much one press over a selection may cover. */
      readonly limits: Pick<SetupCheckView, "maxSelected" | "maxSearched">;
    }
  | { readonly kind: "checking" | "notPermitted" | "unread"; readonly sentence: string }
  | {
      readonly kind: "failed";
      /**
       * The failed check of the step the settings page shows as current: the connection, then the
       * webhook, then the first other one, as the server's refusal names it. Undefined where the
       * answer named none.
       */
      readonly check: SetupCheckKind | undefined;
      readonly reason: SetupFailureReason | null;
      readonly sentence: string;
    };

const STEP_ORDER: readonly SetupCheckKind[] = ["connection", "callback"];

/**
 * A failed read holds the controls even beside an earlier ready answer, because a query keeps that
 * answer after a later read fails.
 *
 * @param view the last answer
 * @param error why the last read failed, or null where it did not
 */
export function setupStateOf(view: SetupCheckView | undefined, error: unknown): SetupState {
  if (isPermissionRefusal(error)) {
    return { kind: "notPermitted", sentence: SETUP_NEEDS_VIDEOS_VIEW };
  }
  if (error !== null) return { kind: "unread", sentence: SETUP_COULD_NOT_BE_READ_ELSEWHERE };
  if (view === undefined) return { kind: "checking", sentence: SETUP_IS_BEING_CHECKED };
  if (view.ready) return { kind: "ready", sentence: null, limits: view };

  const failed = view.items.filter((item) => item.state === "failed");
  const step =
    STEP_ORDER.map((kind) => failed.find((item) => item.kind === kind)).find(
      (item) => item !== undefined,
    ) ?? failed.at(0);
  const reason = step?.reason ?? null;
  return {
    kind: "failed",
    check: step?.kind,
    reason,
    sentence: setupIncompleteReason(step?.kind, reason),
  };
}

/**
 * What the setup says where Whisparr refuses the API key, or null where it does not. A read of one
 * entity answers the same for that key as for another fault.
 */
export function keyRefusedSentence(setup: SetupState): string | null {
  return setup.kind === "failed" && setup.reason === "keyRejected" ? setup.sentence : null;
}
