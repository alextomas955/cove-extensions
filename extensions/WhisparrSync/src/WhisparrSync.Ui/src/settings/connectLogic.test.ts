import { describe, expect, it } from "vitest";

import { CONNECTED } from "../common/lib/testAnswers";
import type { ConnectionFailureKind, ConnectionTestView } from "../wire";
import {
  CONNECT_NEEDS_A_KEY_FOR_THIS_ADDRESS,
  CONNECT_NEEDS_AN_ADDRESS_FIRST,
  TEST_IS_STILL_RUNNING,
} from "./settingsCopy";
import { testOutcome, testUnavailability } from "./connectLogic";

// Transcribed by hand from the C# enum, less "connected". A list derived from the module under test
// would always agree.
const REFUSAL_KINDS: readonly ConnectionFailureKind[] = [
  "notConfigured",
  "unreachable",
  "keyRejected",
  "notTheWhisparrApi",
  "versionNotManaged",
];

type RefusalValues = Pick<ConnectionTestView, "address" | "version" | "otherApplication">;

const NO_REFUSAL_VALUES: RefusalValues = { address: null, version: null, otherApplication: null };

// All values present, so a sentence that names one is exercised naming it.
const NAMED: RefusalValues = {
  address: "http://whisparr:6969",
  version: "9.9.9.9999",
  otherApplication: null,
};

function sentenceForKind(kind: ConnectionFailureKind, values: RefusalValues): string {
  const outcome = testOutcome(
    {
      kind: "answered",
      sent: { body: { address: "http://whisparr:6969", apiKey: "typed" } },
      answer: { ...CONNECTED, ...values, kind },
    },
    "",
  );
  return outcome?.sentence ?? "";
}

describe("the four refusals are never collapsed", () => {
  it("gives every kind a sentence with something in it", () => {
    for (const kind of REFUSAL_KINDS) {
      expect(sentenceForKind(kind, NAMED).trim(), kind).not.toBe("");
    }
  });

  it("gives no two kinds the same sentence", () => {
    const sentences = REFUSAL_KINDS.map((kind) => sentenceForKind(kind, NAMED));
    expect(new Set(sentences).size).toBe(REFUSAL_KINDS.length);
  });

  it("still says something when the response named no values", () => {
    for (const kind of REFUSAL_KINDS) {
      expect(sentenceForKind(kind, NO_REFUSAL_VALUES).trim(), kind).not.toBe("");
    }
    expect(
      new Set(REFUSAL_KINDS.map((kind) => sentenceForKind(kind, NO_REFUSAL_VALUES))).size,
    ).toBe(REFUSAL_KINDS.length);
  });
});

describe("a test that runs", () => {
  it.each([
    ["the address it sent", "http://typed:6969", "Cove is testing http://typed:6969."],
    ["the stored address where it sent none", null, "Cove is testing http://stored:6969."],
  ])("names %s", (_named, address, sentence) => {
    expect(
      testOutcome(
        { kind: "inFlight", sent: { body: { address, apiKey: null } } },
        "http://stored:6969",
      ),
    ).toEqual({ kind: "muted", sentence });
  });
});

describe("what each refusal names", () => {
  it("names the address that was tried when nothing answered", () => {
    expect(sentenceForKind("unreachable", NAMED)).toContain(NAMED.address);
  });

  it("names the address that answered as something else", () => {
    expect(sentenceForKind("notTheWhisparrApi", NAMED)).toContain(NAMED.address);
  });

  it("names the version found on a version it does not manage", () => {
    expect(sentenceForKind("versionNotManaged", NAMED)).toContain("9.9.9.9999");
  });

  it("sends an unreachable address to the address and to Whisparr, not to waiting", () => {
    expect(sentenceForKind("unreachable", NAMED)).toBe(
      "Whisparr did not answer at http://whisparr:6969. Check that it is running.",
    );
  });

  it("tells an earlier Whisparr that only v5 works", () => {
    expect(sentenceForKind("versionNotManaged", { ...NAMED, version: "2.2.0.231" })).toBe(
      "That address is Whisparr 2.2.0.231. Whisparr Sync needs Whisparr v5. Enter the address of a Whisparr v5 instance.",
    );
  });

  it("names the other application from the value that instance sent", () => {
    const sentence = sentenceForKind("versionNotManaged", {
      address: NAMED.address,
      version: "5.14.0.9383",
      otherApplication: "Radarr",
    });

    expect(sentence).toContain("Radarr");
    expect(sentence).toContain("5.14.0.9383");
  });

  it("sends a turned-down key to the key rather than to the address", () => {
    const sentence = sentenceForKind("keyRejected", NAMED);

    expect(sentence).toContain("key");
    expect(sentence).not.toContain(NAMED.address);
  });
});

describe("why Test cannot be pressed", () => {
  const READY = {
    running: false,
    address: "http://whisparr:6969",
    apiKey: "typed",
    testsStored: false,
  } as const;

  it("offers the press where the pair is complete", () => {
    expect(testUnavailability(READY)).toBeNull();
  });

  it("names the test still running before it looks at the pair", () => {
    expect(testUnavailability({ ...READY, running: true, address: "" })).toBe(
      TEST_IS_STILL_RUNNING,
    );
  });

  it("asks for an address that is blank or space alone", () => {
    for (const address of ["", "   "]) {
      expect(testUnavailability({ ...READY, address })).toBe(CONNECT_NEEDS_AN_ADDRESS_FIRST);
    }
  });

  // A stored key cannot be sent back, so only a test against the stored connection may go without
  // a typed one.
  it("asks for a key only where the test does not ask about the stored connection", () => {
    expect(testUnavailability({ ...READY, apiKey: "" })).toBe(CONNECT_NEEDS_A_KEY_FOR_THIS_ADDRESS);
    expect(testUnavailability({ ...READY, apiKey: "", testsStored: true })).toBeNull();
  });
});
