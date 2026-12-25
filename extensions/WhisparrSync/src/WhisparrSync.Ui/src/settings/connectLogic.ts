/**
 * Pure rules for the connect surface: the sentence a refusal reads as, and when a typed address
 * stops being the one a result describes.
 *
 * Relative imports only, so this module runs with no environment. The wire types arrive as
 * `import type`, which erases at runtime.
 */
import type { ConnectionFailureKind, ConnectionTestView } from "../wire";
import { connectionFailure, fullAddressNeeded, KEY_REFUSED } from "../common/ui/copy";
import {
  CONNECT_ADDRESS,
  CONNECT_NEEDS_A_KEY_FOR_THIS_ADDRESS,
  CONNECT_NEEDS_AN_ADDRESS_FIRST,
  CONNECT_TEST_DID_NOT_RUN,
  connectedSentence,
  connectTestingSentence,
  connectVersionNotManagedSentence,
  TEST_IS_STILL_RUNNING,
} from "./settingsCopy";

export type RefusalKind = Exclude<ConnectionFailureKind, "connected">;

export function sentenceForKind(
  kind: RefusalKind,
  values: Pick<ConnectionTestView, "address" | "version" | "otherApplication">,
): string {
  switch (kind) {
    case "notConfigured":
      return fullAddressNeeded(CONNECT_ADDRESS);
    case "unreachable":
      return connectionFailure("unreachable", values.address);
    case "keyRejected":
      return KEY_REFUSED;
    case "notTheWhisparrApi":
      return connectionFailure("notWhisparr", values.address);
    case "versionNotManaged":
      return connectVersionNotManagedSentence(values.version, values.otherApplication);
  }
}

/**
 * Trims space and trailing separators, and folds the case of the scheme and host. Nothing is added:
 * an address with no scheme is left without one, so it is refused and named rather than guessed at.
 */
function normaliseAddress(raw: string): string {
  const trimmed = raw.trim();
  let end = trimmed.length;
  while (trimmed.endsWith("/", end)) end -= 1;
  return trimmed.slice(0, end).replace(/^[^/]*\/\/[^/]*/, (origin) => origin.toLowerCase());
}

/**
 * Whether `next` points somewhere other than `previous`, and so whether a result taken against the
 * previous one still describes the field.
 *
 * Letter case counts in the path, because a reverse proxy can serve Whisparr under a path that is
 * case-sensitive.
 */
export function isAddressEdit(previous: string, next: string): boolean {
  return normaliseAddress(previous) !== normaliseAddress(next);
}

/**
 * A test result, and the address it describes. The address is carried rather than read from the
 * field, so an edit made while the request was in flight does not relabel the answer.
 */
export type TransientTest =
  | { readonly phase: "none" }
  | { readonly phase: "running"; readonly address: string }
  | { readonly phase: "answered"; readonly address: string; readonly result: ConnectionTestView }
  | { readonly phase: "failed"; readonly address: string };

/** No test has been run, or the last one no longer describes the field. */
export const NO_TRANSIENT_TEST: TransientTest = { phase: "none" };

/**
 * The result left on screen after the address field changes. An edit that moves the address retires
 * it, and so does an emptied field: there is no address left for a result to be about.
 */
export function afterAddressEdit(
  test: TransientTest,
  previous: string,
  next: string,
): TransientTest {
  return normaliseAddress(next) === "" || isAddressEdit(previous, next) ? NO_TRANSIENT_TEST : test;
}

/**
 * Why Test cannot be pressed, or null where it can.
 *
 * A stored key cannot be sent back, so testing a changed address needs a typed key. Testing the
 * address as stored does not, because that test asks about the stored connection.
 *
 * @param running whether a test is still on its way
 * @param address the address as typed
 * @param apiKey the key typed this session, which is blank where the stored one is to stand
 * @param testsStored whether Test asks about the stored connection rather than the typed pair
 */
export function testUnavailability({
  running,
  address,
  apiKey,
  testsStored,
}: {
  running: boolean;
  address: string;
  apiKey: string;
  testsStored: boolean;
}): string | null {
  if (running) return TEST_IS_STILL_RUNNING;
  if (address.trim() === "") return CONNECT_NEEDS_AN_ADDRESS_FIRST;
  if (!testsStored && apiKey === "") return CONNECT_NEEDS_A_KEY_FOR_THIS_ADDRESS;
  return null;
}

/**
 * The field a test answer blames, so that field is marked: the key for a refused key, the address
 * for an answer that came from the wrong place or from nowhere. Null where no field is at fault.
 */
export function invalidFieldOf(test: TransientTest): "address" | "key" | null {
  if (test.phase !== "answered") return null;
  switch (test.result.kind) {
    case "keyRejected":
      return "key";
    case "unreachable":
    case "notTheWhisparrApi":
    case "versionNotManaged":
      return "address";
    case "connected":
    case "notConfigured":
      return null;
  }
}

/** What the last test says beside its control, or a null sentence while there is none. */
export function testOutcome(test: TransientTest): {
  kind: "muted" | "error" | "success";
  sentence: string | null;
} {
  switch (test.phase) {
    case "none":
      return { kind: "muted", sentence: null };
    case "running":
      return { kind: "muted", sentence: connectTestingSentence(test.address) };
    case "failed":
      return { kind: "error", sentence: CONNECT_TEST_DID_NOT_RUN };
    case "answered":
      return test.result.kind === "connected"
        ? { kind: "success", sentence: connectedSentence(test.result.version) }
        : { kind: "error", sentence: sentenceForKind(test.result.kind, test.result) };
  }
}
