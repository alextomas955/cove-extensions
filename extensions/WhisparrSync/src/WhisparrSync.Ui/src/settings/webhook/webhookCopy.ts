/** The sentences of the import webhook. */
import type { RegistrationRefusalKind } from "../../wire";
// The e2e specs load this module under Node, which resolves only an explicit extension.
import { CHANGE_DID_NOT_FINISH } from "../../common/ui/copy.ts";

export const WEBHOOK_STEP_BODY =
  "When Whisparr finishes a download, it tells Cove. Cove then adds the file to your library.";

export const WEBHOOK_CONNECT = "Connect Whisparr to Cove";

export const WEBHOOK_CONNECTING = "Connecting";

export const WEBHOOK_TRYING = "Whisparr is trying the addresses of the computer Cove runs on.";

export const WEBHOOK_UNREACHED = "Whisparr could not reach Cove at these addresses:";

/** @param reason "the connection was refused", "no answer", or Whisparr's own words */
export function unreachedLine(address: string, reason: string): string {
  return `${address} - ${reason}`;
}

export const WEBHOOK_ADDRESS = "Address Whisparr can reach Cove at";

export const WEBHOOK_ADDRESS_PLACEHOLDER = "http://192.168.1.10:5073"; // NOSONAR

export const WEBHOOK_ADDRESS_HELPER =
  "Whisparr calls this address when a download finishes. Use the address of the computer Cove runs on, with Cove's port.";

export const WEBHOOK_TRY = "Try this address";

export const WEBHOOK_BY_HAND_TITLE = "Add the webhook in Whisparr yourself";

/** The full webhook URL to paste into Whisparr, in Whisparr's own field name. */
export const WEBHOOK_URL = "Webhook URL";

export const WEBHOOK_COPY = "Copy URL";

/**
 * How to add the webhook in Whisparr by hand, in Whisparr's own field names. The secret goes in a
 * header rather than the address, where proxies can log it.
 */
export const WEBHOOK_BY_HAND =
  'Add a Webhook connection in Whisparr\'s Settings → Connect. Paste the URL into "Webhook URL". Add this header under "Headers".';

/** Stands where the webhook secret would be. The secret is shown only where it cannot be copied. */
export const WEBHOOK_SECRET_MASK = "••••••••";

export const WEBHOOK_COPY_SECRET = "Copy header value";

export const WEBHOOK_STATUS_NOT_READ =
  "Cove could not read the webhook status. Select Check again.";

export const WEBHOOK_COPIED = "Copied.";

export const WEBHOOK_CLIPBOARD_NOT_REACHED =
  "Cove could not copy. Select the URL and copy it yourself.";

export const WEBHOOK_SECRET_CLIPBOARD_NOT_REACHED =
  "Cove could not copy. Select the value and copy it yourself.";

/** Nothing was sent to Whisparr. */
export const WEBHOOK_REGISTRATION_FAILED = "Cove could not register the webhook. Try again.";

/** What stopped a registration, where no words of Whisparr's own belong to it. */
export const WEBHOOK_NOT_REGISTERED: Record<Exclude<RegistrationRefusalKind, "refused">, string> = {
  notFinished: CHANGE_DID_NOT_FINISH,
  notConfirmed: "Whisparr accepted the webhook, but Cove could not confirm it. Try again.",
  notKept: "Whisparr accepted the webhook, but did not keep it. Try again.",
  notSent: WEBHOOK_REGISTRATION_FAILED,
  noWebhookOffered:
    "Whisparr does not offer a Webhook connection. Check Whisparr's Settings → Connect.",
  nameInUse:
    'Whisparr already has a connection named "Cove Whisparr Sync". Remove it in Whisparr\'s Settings → Connect, then try again.',
};

/**
 * Whisparr answered and declined.
 *
 * @param said Whisparr's own words, or null where it gave none
 * @param keepsEarlierWebhook whether the webhook it had goes on delivering
 */
export function webhookRefusedSentence(said: string | null, keepsEarlierWebhook: boolean): string {
  const refused = keepsEarlierWebhook
    ? "Whisparr refused the webhook and keeps the one it already has."
    : "Whisparr refused the webhook.";
  return said === null
    ? `${refused} The reason is in Whisparr's System → Log Files.`
    : `${refused} Whisparr said: ${said}`;
}

/**
 * The callback status before Cove has looked.
 *
 * Never merged with the not-registered sentence below. "Not looked yet" and "not there" send a
 * reader somewhere different.
 */
export const CALLBACK_NOT_CHECKED_YET = "Cove has not checked the import webhook yet.";

export const CALLBACK_NOT_REGISTERED = "Whisparr does not have Cove's import webhook.";

export const CALLBACK_REGISTERED_WITH_NO_EVENTS = "No import yet.";

/**
 * Whisparr's own test of the address is not an import and does not count.
 *
 * @param when how long ago it arrived, as the page words an age
 */
export function callbackLastImportSentence(when: string): string {
  return `Last import: ${when}.`;
}

export const REGISTRATION_IS_STILL_RUNNING = "Whisparr is still trying an address.";

export const NOTHING_TO_REGISTER = "Enter an address first.";

export const NOTHING_TO_COPY = "Enter the webhook URL first.";

/** Shown, with no control to dismiss it, while deliveries still carry the webhook secret in the URL. */
export const LESS_PRIVATE_FORM_NOTE =
  "The webhook secret is in the URL, where proxies can log it. To move it to a header, select Try this address in Connection → Import webhook.";
