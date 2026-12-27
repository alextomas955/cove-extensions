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
 * A stored key cannot be sent back, so testing a changed address needs a typed key.
 *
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

/** Null where no field is at fault. */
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
