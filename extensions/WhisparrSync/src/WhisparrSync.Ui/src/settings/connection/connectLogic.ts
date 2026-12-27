/**
 * Pure rules for the connect surface: why a test cannot be pressed, and what the last one says.
 *
 * Relative imports only, so this module runs with no environment. The wire types arrive as
 * `import type`, which erases at runtime.
 */
import type { ConnectionFailureKind, ConnectionTestRequest, ConnectionTestView } from "../../wire";
import type { Press } from "../../common/lib/pressLogic";
import { KEY_REFUSED } from "../../common/ui/copy";
import type { StatusOutcome } from "../../common/ui/OutcomeLine";
import {
  connectionFailure,
  fullAddressNeeded,
  CONNECT_NEEDS_AN_ADDRESS_FIRST,
} from "../settingsCopy";
import {
  CONNECT_ADDRESS,
  CONNECT_NEEDS_A_KEY_FOR_THIS_ADDRESS,
  CONNECT_TEST_DID_NOT_RUN,
  connectedSentence,
  connectTestingSentence,
  connectVersionNotManagedSentence,
  TEST_IS_STILL_RUNNING,
} from "./connectionCopy";

export type TestPress = Press<{ readonly body: ConnectionTestRequest }, ConnectionTestView>;

function sentenceForKind(
  kind: Exclude<ConnectionFailureKind, "connected">,
  { version, otherApplication }: ConnectionTestView,
  address: string,
): string {
  switch (kind) {
    case "notConfigured":
      return fullAddressNeeded(CONNECT_ADDRESS);
    case "unreachable":
      return connectionFailure("unreachable", address);
    case "keyRejected":
      return KEY_REFUSED;
    case "notWhisparr":
      return connectionFailure("notWhisparr", address);
    case "versionNotManaged":
      return connectVersionNotManagedSentence(version, otherApplication);
  }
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
 * for one that cannot be read or that Whisparr v5 did not answer at. Null where no field is at fault.
 */
export function invalidFieldOf(test: TestPress): "address" | "key" | null {
  if (test.kind !== "answered") return null;
  switch (test.answer.kind) {
    case "keyRejected":
      return "key";
    case "notConfigured":
    case "unreachable":
    case "notWhisparr":
    case "versionNotManaged":
      return "address";
    case "connected":
      return null;
  }
}

/**
 * What the last test says beside its control, or null while there is none.
 *
 * @param address the address the form holds, which a test of the stored connection asks about
 */
export function testOutcome(test: TestPress, address: string): StatusOutcome | null {
  switch (test.kind) {
    case "atRest":
      return null;
    case "inFlight":
      return {
        kind: "muted",
        sentence: connectTestingSentence(test.sent.body.address ?? address),
      };
    case "unanswered":
    case "refused":
      return { kind: "error", sentence: CONNECT_TEST_DID_NOT_RUN };
    case "answered": {
      const { kind } = test.answer;
      return kind === "connected"
        ? { kind: "success", sentence: connectedSentence(test.answer.version) }
        : {
            kind: "error",
            sentence: sentenceForKind(kind, test.answer, test.answer.address ?? address),
          };
    }
  }
}
