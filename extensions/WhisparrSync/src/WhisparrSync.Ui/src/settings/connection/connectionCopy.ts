/** The sentences of the connection form and its test. */
// The e2e specs load this module under Node, which resolves only an explicit extension.
import { connectedTitle } from "../settingsCopy.ts";

/**
 * The Whisparr API answered on a version this product does not manage, or another application
 * answered in its place.
 */
export function connectVersionNotManagedSentence(
  version: string | null,
  otherApplication: string | null,
): string {
  if (otherApplication !== null) {
    const found = version === null ? otherApplication : `${otherApplication} ${version}`;
    return `That address is ${found}. Enter the Whisparr v5 address.`;
  }
  return version === null
    ? "That address is not Whisparr v5. Enter the Whisparr v5 address."
    : `That address is Whisparr ${version}. Whisparr Sync needs Whisparr v5. Enter the address of a Whisparr v5 instance.`;
}

export const TEST_IS_STILL_RUNNING = "The test is running.";

/**
 * Why a typed address cannot be tested on its own. A stored key cannot be sent back out, so a test
 * of an address that is not the stored one needs a key typed beside it.
 */
export const CONNECT_NEEDS_A_KEY_FOR_THIS_ADDRESS =
  "Enter the Whisparr API key to test this address.";

export const CONNECT_ADDRESS = "Whisparr address";

export const CONNECT_ADDRESS_HELPER =
  "The address Cove uses to reach Whisparr, such as http://192.168.1.10:6969."; // NOSONAR

/** Names no example, because the stored address in the field is one. */
export const CONNECT_STORED_ADDRESS_HELPER = "The address Cove uses to reach Whisparr.";

export const CONNECT_API_KEY = "API key";

export const CONNECT_API_KEY_HELPER = "Leave blank to keep the stored key.";

/** Stated once the address is edited, because the stored key belongs to the stored address. */
export const CONNECT_API_KEY_FOR_NEW_ADDRESS = "A new address needs the API key again.";

export const CONNECT_API_KEY_WHERE = "Copy the API key from Whisparr's Settings → General.";

export const CONNECT_API_KEY_REENTER = "Enter the API key from Whisparr's Settings → General.";

export const CONNECT_WEB_ADDRESS_SUMMARY = "My browser opens Whisparr at a different address";

export const CONNECT_WEB_ADDRESS_HELPER =
  "Links from Cove to Whisparr's pages open this address. Enter it with http:// or https://. Leave blank to use the Whisparr address.";

/** The key goes at the next save. */
export const CONNECT_CLEAR_STORED_KEY = "Clear stored key";

export const CONNECT_KEEP_STORED_KEY = "Keep stored key";

export const CONNECT_TESTING = "Testing…";

export const CONNECT_TEST = "Test connection";

export const KEY_WILL_BE_REMOVED_ON_SAVE = "The key is removed when you save.";

export function connectTestingSentence(address: string): string {
  return `Cove is testing ${address}.`;
}

/** The test itself never ran, which says nothing about the instance. */
export const CONNECT_TEST_DID_NOT_RUN = "Cove could not run the test. Try again.";

export function connectedSentence(version: string | null): string {
  return `${connectedTitle(version)}.`;
}

export const CONNECT_SAVE_FAILED =
  "Whisparr answered, but Cove could not save the connection. Select Connect again.";

/** That a key is held, which says nothing about whether it is valid. Never any part of the key. */
export const KEY_IS_SET = "Key stored";

export const SETUP_CONNECT = "Connect";

export const SETUP_CONNECTING = "Connecting…";
