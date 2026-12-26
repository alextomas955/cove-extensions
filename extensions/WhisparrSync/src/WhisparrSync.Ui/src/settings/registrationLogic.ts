import type { CallbackView, RegisterCallbackRequest } from "../wire";
import type { Press } from "../common/lib/pressLogic";
import type { AsyncRead } from "../common/ui/asyncRegionLogic";
import type { StatusOutcome } from "../common/ui/OutcomeLine";
import { hasFailed } from "./changeFailureLogic";
import { describeInstant } from "./relativeTimeLogic";
import {
  CALLBACK_NOT_CHECKED_YET,
  CALLBACK_NOT_REGISTERED,
  CALLBACK_REGISTERED_WITH_NO_EVENTS,
  callbackLastImportSentence,
  NOTHING_TO_REGISTER,
  REGISTRATION_IS_STILL_RUNNING,
  WEBHOOK_REGISTRATION_FAILED,
  webhookReachedSentence,
  webhookRefusedSentence,
} from "./settingsCopy";

/**
 * How the view's status reads as of `nowMs`.
 *
 * Never-checked and not-registered stay apart. "Not looked yet" and "not there" send a user
 * somewhere different. Registered with no import is muted rather than a warning: a registration has
 * already passed Whisparr's own test post to the address, and no import is the normal state until
 * Whisparr imports a file.
 */
export function describeRegistration(
  { status, lastImportAtUtc }: CallbackView,
  nowMs: number,
): { readonly sentence: string; readonly tone: "warning" | "muted" } {
  switch (status) {
    case "notCheckedYet":
      return { sentence: CALLBACK_NOT_CHECKED_YET, tone: "muted" };
    case "notRegistered":
      return { sentence: CALLBACK_NOT_REGISTERED, tone: "warning" };
    case "registered":
      return {
        sentence:
          lastImportAtUtc === null
            ? CALLBACK_REGISTERED_WITH_NO_EVENTS
            : callbackLastImportSentence(describeInstant(lastImportAtUtc, nowMs)),
        tone: "muted",
      };
  }
}

/**
 * What the last registration came to, or null where there is nothing to say of it. The addresses
 * Whisparr did not reach are listed apart.
 *
 * @param answer the last answer, which stays while the next registration runs
 * @param reached the address it was stored at, or null
 */
export function registrationOutcome(
  press: Press<{ readonly body: RegisterCallbackRequest }, CallbackView>,
  answer: CallbackView | null,
  reached: string | null,
): StatusOutcome | null {
  if (hasFailed(press)) return { kind: "error", sentence: WEBHOOK_REGISTRATION_FAILED };
  const refusal = answer?.refusal ?? null;
  if (refusal !== null) return { kind: "error", sentence: webhookRefusedSentence(refusal) };
  return reached === null ? null : { kind: "success", sentence: webhookReachedSentence(reached) };
}

/**
 * Whether the callback can be registered at all, or a sentence saying why not.
 *
 * A failed connection check outranks the rest, because the others clear on their own. No other setup
 * check stops it, because registering is how the webhook check passes.
 *
 * @param input.address the address typed to try, or null when Cove looks for one itself
 */
export function registerRefusal(input: {
  readonly connectionReason: string | null;
  readonly registering: boolean;
  readonly address: string | null;
}): string | null {
  if (input.connectionReason !== null) return input.connectionReason;
  if (input.registering) return REGISTRATION_IS_STILL_RUNNING;
  return input.address?.trim() === "" ? NOTHING_TO_REGISTER : null;
}

/**
 * Whether the standing note about the secret's place is shown.
 *
 * Keyed on where a delivery carried its secret. A hand-pasted address carries it in the address.
 */
export function shouldShowLessPrivateFormNote(view: CallbackView): boolean {
  return view.lastEventSecretPosition === "address";
}

/**
 * The read state the status renders through.
 *
 * Never-checked is the genuine zero here. It is not an answer saying the callback is absent. A later
 * read that failed is carried only beside another status, because with nothing to keep on screen the
 * failure would replace the genuine zero with an error.
 *
 * @param view the last answer, or null until one has arrived
 */
export function registrationRead(view: CallbackView | null, failed: boolean): AsyncRead {
  if (view === null) return { reading: !failed, failed, hasContent: false };
  const hasContent = view.status !== "notCheckedYet";
  return { reading: false, failed: hasContent && failed, hasContent };
}
