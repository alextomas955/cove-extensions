import type { ConnectionFailureKind, ConnectionTestRequest, ConnectionTestView } from "../../wire";
import type { Press } from "../../common/lib/press";
import { KEY_REFUSED, WHISPARR_TOO_OLD, whisparrVersionTooOld } from "../../common/ui/copy";
import type { Outcome } from "../../common/ui/OutcomeLine";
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
    case "versionTooOld":
      return version === null ? WHISPARR_TOO_OLD : whisparrVersionTooOld(version);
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
    // The address and the key are right, and only an update of Whisparr helps.
    case "versionTooOld":
    case "connected":
      return null;
  }
}

export function testOutcome(test: TestPress, address: string): Outcome | null {
  switch (test.kind) {
    case "atRest":
      return null;
    case "inFlight":
      return {
        mark: "busy",
        sentence: connectTestingSentence(test.sent.body.address ?? address),
      };
    case "unanswered":
    case "refused":
      return { mark: "problem", sentence: CONNECT_TEST_DID_NOT_RUN };
    case "answered": {
      const { kind } = test.answer;
      return kind === "connected"
        ? { mark: "done", sentence: connectedSentence(test.answer.version) }
        : {
            mark: "problem",
            sentence: sentenceForKind(kind, test.answer, test.answer.address ?? address),
          };
    }
  }
}
