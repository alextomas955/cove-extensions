import { describe, expect, it } from "vitest";

import type { ConnectionTestView, WhisparrSyncConnectionSettingsView } from "../wire";
import {
  CONNECT_NEEDS_A_KEY_FOR_THIS_ADDRESS,
  CONNECT_NEEDS_AN_ADDRESS_FIRST,
  TEST_IS_STILL_RUNNING,
} from "./settingsCopy";
import {
  isAddressEdit,
  recordedRead,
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
      "Nothing answered at http://whisparr:6969. Check the address and port, and that Whisparr is running.",
    );
  });

  it("tells an earlier Whisparr that only v5 works, and where v5 comes from", () => {
    expect(sentenceForKind("versionNotManaged", { ...NAMED, version: "3.0.1.1234" })).toBe(
      "That instance is Whisparr 3.0.1.1234. Whisparr Sync works only with Whisparr v5. Whisparr v5 has no release channel yet, so use a develop build.",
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

  // The server's same-address rule folds case. A browser that did not would discard a result the
  // server would have kept.
  it("reports no edit for a change of letter case", () => {
    expect(isAddressEdit("http://whisparr:6969", "HTTP://WHISPARR:6969")).toBe(false);
    expect(isAddressEdit("HTTP://HOST:6969", "http://host:6969/")).toBe(false);
  });

  it("reports an edit for a change that does", () => {
    expect(isAddressEdit("http://whisparr:6969", "http://whisparr:6970")).toBe(true);
    expect(isAddressEdit("http://whisparr:6969", "https://whisparr:6969")).toBe(true);
    expect(isAddressEdit("http://whisparr:6969", "")).toBe(true);
  });
});

const NOTHING_STORED: WhisparrSyncConnectionSettingsView = {
  address: "",
  keyIsSet: false,
  recordedVersion: null,
  versionVerifiedAtUtc: null,
  lastReachableAtUtc: null,
};

describe("the four-way read the recorded lines render through", () => {
  it("is the genuine zero for a connection nothing has ever reached", () => {
    expect(recordedRead(NOTHING_STORED, false).hasContent).toBe(false);
    expect(
      recordedRead({ ...NOTHING_STORED, lastReachableAtUtc: "2026-06-24T11:00:00Z" }, false)
        .hasContent,
    ).toBe(true);
    expect(
      recordedRead({ ...NOTHING_STORED, recordedVersion: "3.3.8.1097" }, false).hasContent,
    ).toBe(true);
  });
});

describe("why Test cannot be pressed", () => {
  const READY = {
    shared: null,
    running: false,
    address: "http://whisparr:6969",
    apiKey: "typed",
    testsStored: false,
  } as const;

  it("offers the press where the pair is complete", () => {
    expect(testUnavailability(READY)).toBeNull();
  });

  // The page states its shared reason once, at its own notice, so every control repeats that one
  // rather than reaching its own conclusion underneath it.
  it("repeats the page's shared reason over every reason of its own", () => {
    const shared = "The settings could not be read.";

    expect(testUnavailability({ ...READY, shared })).toBe(shared);
    expect(testUnavailability({ ...READY, shared, running: true })).toBe(shared);
    expect(testUnavailability({ ...READY, shared, address: "", apiKey: "" })).toBe(shared);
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
