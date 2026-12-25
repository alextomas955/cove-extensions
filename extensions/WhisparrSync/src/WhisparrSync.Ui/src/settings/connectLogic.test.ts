import { describe, expect, it } from "vitest";

import type { ConnectionTestView } from "../wire";
import {
  CONNECT_NEEDS_A_KEY_FOR_THIS_ADDRESS,
  CONNECT_NEEDS_AN_ADDRESS_FIRST,
  TEST_IS_STILL_RUNNING,
} from "./settingsCopy";
import {
  isAddressEdit,
  sentenceForKind,
  testUnavailability,
  type RefusalKind,
} from "./connectLogic";

// Transcribed by hand from the C# enum, less "connected". A list derived from the module under test
// would always agree.
const REFUSAL_KINDS: readonly RefusalKind[] = [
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
      "Cove could not reach Whisparr at http://whisparr:6969. Start Whisparr, or correct the address.",
    );
  });

  it("tells an earlier Whisparr that only v5 works", () => {
    expect(sentenceForKind("versionNotManaged", { ...NAMED, version: "3.0.1.1234" })).toBe(
      "That address is Whisparr 3.0.1.1234. Whisparr Sync needs Whisparr v5. Enter the address of a Whisparr v5 instance.",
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

describe("deciding whether a result still describes the field", () => {
  it("reports no edit for a change that does not move the address", () => {
    expect(isAddressEdit("http://whisparr:6969", "http://whisparr:6969/")).toBe(false);
    expect(isAddressEdit("http://whisparr:6969", "  http://whisparr:6969 ")).toBe(false);
  });

  it("reports no edit for a change of letter case in the scheme or host", () => {
    expect(isAddressEdit("http://whisparr:6969", "HTTP://WHISPARR:6969")).toBe(false);
    expect(isAddressEdit("HTTP://HOST:6969", "http://host:6969/")).toBe(false);
  });

  // A reverse proxy can serve Whisparr under a path that is case-sensitive.
  it("reports an edit for a change of letter case in the path", () => {
    expect(isAddressEdit("http://nas/Whisparr", "http://nas/whisparr")).toBe(true);
    expect(isAddressEdit("http://nas/whisparr", "HTTP://NAS/whisparr/")).toBe(false);
  });

  it("reports an edit for a change that does", () => {
    expect(isAddressEdit("http://whisparr:6969", "http://whisparr:6970")).toBe(true);
    expect(isAddressEdit("http://whisparr:6969", "https://whisparr:6969")).toBe(true);
    expect(isAddressEdit("http://whisparr:6969", "")).toBe(true);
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
