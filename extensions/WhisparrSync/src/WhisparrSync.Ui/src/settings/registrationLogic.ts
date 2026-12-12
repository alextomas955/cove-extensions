import type { CallbackView } from "../wire";
import { storedRead, type AsyncRead } from "../common/ui/asyncRegionLogic";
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
 * Registered with no imports is its own rendering, not a shade of registered. That combination is
 * the tell for an address mismatch, and plain success would hide it.
 */
type RegistrationRendering = "notCheckedYet" | "notRegistered" | "registeredWithNoEvents";

interface RegistrationDescription {
  readonly sentence: string;
  readonly tone: "success" | "warning" | "muted";
}

// Total by type, so a rendering added to the union fails the build instead of compiling silently.
const DESCRIPTIONS: Record<RegistrationRendering, RegistrationDescription> = {
  notCheckedYet: { sentence: CALLBACK_NOT_CHECKED_YET, tone: "muted" },
  notRegistered: { sentence: CALLBACK_NOT_REGISTERED, tone: "warning" },
  registeredWithNoEvents: { sentence: CALLBACK_REGISTERED_WITH_NO_EVENTS, tone: "warning" },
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
            tone: "success",
          };
  }
}

/**
 * Whether the callback can be registered at all, or a sentence saying why not.
 *
 * A failed connection check outranks the rest, then the page's shared reason: the others clear on
 * their own. No other setup check stops it, because registering is how the webhook check passes.
 */
export function registerRefusal(input: {
  readonly connectionReason: string | null;
  readonly sharedReason: string | null;
  readonly registering: boolean;
  readonly address: string;
}): string | null {
  if (input.connectionReason !== null) return input.connectionReason;
  if (input.sharedReason !== null) return input.sharedReason;
  if (input.registering) return REGISTRATION_IS_STILL_RUNNING;
  return input.address.trim() === "" ? NOTHING_TO_REGISTER : null;
}

/**
 * Whether `address` names this machine by `localhost` or a loopback address.
 *
 * An address that does not parse names no host, and reads as false.
 */
export function callbackAddressIsLocal(address: string): boolean {
  let host: string;
  try {
    host = new URL(address.trim()).hostname;
  } catch {
    return false;
  }
  return host === "localhost" || host === "[::1]" || /^127(\.\d{1,3}){3}$/.test(host);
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
 * Never-checked is the genuine zero here. It is not an answer saying the callback is absent.
 */
export function registrationRead(view: CallbackView | null, failed: boolean): AsyncRead {
  return storedRead(view === null ? null : view.status !== "notCheckedYet", failed);
}
