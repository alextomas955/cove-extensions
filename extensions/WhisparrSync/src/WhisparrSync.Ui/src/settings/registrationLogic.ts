import type { CallbackView } from "../wire";
import type { AsyncRead } from "../common/ui/asyncRegionLogic";
import { describeInstant } from "./relativeTimeLogic";
import {
  CALLBACK_NOT_CHECKED_YET,
  CALLBACK_NOT_REGISTERED,
  CALLBACK_REGISTERED_WITH_NO_EVENTS,
  callbackLastImportSentence,
  NOTHING_TO_REGISTER,
  REGISTRATION_IS_STILL_RUNNING,
} from "./settingsCopy";

/**
 * The fixed ways the status reads. Registered and delivering reads with the age of the last import.
 *
 * Registered with no imports is its own rendering, muted rather than a warning: a registration has
 * already passed Whisparr's own test post to the address, and no import is the normal state until
 * Whisparr imports a file. A registration that delivers is a standing state, so it is muted too.
 */
type RegistrationRendering = "notCheckedYet" | "notRegistered" | "registeredWithNoEvents";

interface RegistrationDescription {
  readonly sentence: string;
  readonly tone: "warning" | "muted";
}

// Total by type, so a rendering added to the union fails the build instead of compiling silently.
const DESCRIPTIONS: Record<RegistrationRendering, RegistrationDescription> = {
  notCheckedYet: { sentence: CALLBACK_NOT_CHECKED_YET, tone: "muted" },
  notRegistered: { sentence: CALLBACK_NOT_REGISTERED, tone: "warning" },
  registeredWithNoEvents: { sentence: CALLBACK_REGISTERED_WITH_NO_EVENTS, tone: "muted" },
};

/**
 * How the view's status reads as of `nowMs`.
 *
 * Never-checked and not-registered stay apart. "Not looked yet" and "not there" send a user
 * somewhere different.
 */
export function describeRegistration(view: CallbackView, nowMs: number): RegistrationDescription {
  switch (view.status) {
    case "notCheckedYet":
      return DESCRIPTIONS.notCheckedYet;
    case "notRegistered":
      return DESCRIPTIONS.notRegistered;
    case "registered":
      return view.lastImportAtUtc === null
        ? DESCRIPTIONS.registeredWithNoEvents
        : {
            sentence: callbackLastImportSentence(
              describeInstant(view.lastImportAtUtc, nowMs) ?? view.lastImportAtUtc,
            ),
            tone: "muted",
          };
  }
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
