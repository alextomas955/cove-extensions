import { describe, expect, it, test } from "vitest";

import { CONNECTED } from "../../common/lib/testAnswers";
import type { ConnectionFailureKind, ConnectionTestView } from "../../wire";
import { CONNECT_NEEDS_A_KEY_FOR_THIS_ADDRESS, TEST_IS_STILL_RUNNING } from "./connectionCopy";
import { CONNECT_NEEDS_AN_ADDRESS_FIRST } from "../settingsCopy";
import { invalidFieldOf, testOutcome, testUnavailability } from "./connectionTest";

const WHISPARR = "http://whisparr:6969";

const NO_VALUES = { address: null, version: null, otherApplication: null };

test.each<
  [ConnectionFailureKind, Partial<Pick<ConnectionTestView, keyof typeof NO_VALUES>>, string]
>([
  [
    "notConfigured",
    { address: WHISPARR },
    "Enter the full Whisparr address, with http:// or https://.",
  ],
  [
    "unreachable",
    { address: WHISPARR },
    "Cove could not reach Whisparr at http://whisparr:6969. Check the address, and that Whisparr is running. A container name works only if both containers are on the same Docker network.",
  ],
  [
    "unreachable",
    { address: "http://192.168.1.20:6969" },
    "Cove could not reach Whisparr at http://192.168.1.20:6969. Check the address, and that Whisparr is running.",
  ],
  [
    "unreachable",
    { address: "http://whisparr.lan:6969" },
    "Cove could not reach Whisparr at http://whisparr.lan:6969. Check the address, and that Whisparr is running.",
  ],
  ["keyRejected", { address: WHISPARR }, "Whisparr refused the API key."],
  [
    "notWhisparr",
    { address: WHISPARR },
    "http://whisparr:6969 is not the Whisparr API. Check the address and any URL base.",
  ],
  [
    "versionNotManaged",
    { address: WHISPARR, version: "2.2.0.231" },
    "That address is Whisparr 2.2.0.231, but Whisparr Sync needs v5. Enter the Whisparr v5 address.",
  ],
  ["versionNotManaged", {}, "That address is not Whisparr v5. Enter the Whisparr v5 address."],
  [
    "versionNotManaged",
    { address: WHISPARR, otherApplication: "Sonarr" },
    "That address is Sonarr. Enter the Whisparr v5 address.",
  ],
  [
    "versionNotManaged",
    { address: WHISPARR, version: "5.14.0.9383", otherApplication: "Radarr" },
    "That address is Radarr 5.14.0.9383. Enter the Whisparr v5 address.",
  ],
  [
    "versionTooOld",
    { address: WHISPARR, version: "5.0.0.558" },
    "Whisparr 5.0.0.558 is too old for Whisparr Sync. Update Whisparr to the latest version.",
  ],
])("a test that ends as %s, with %o, says: %s", (kind, values, sentence) =>
  expect(
    testOutcome(
      {
        kind: "answered",
        sent: { body: { address: WHISPARR, apiKey: "typed" } },
        answer: { ...CONNECTED, ...NO_VALUES, ...values, kind },
      },
      "",
    ),
  ).toEqual({ mark: "problem", sentence }),
);

// Only an update of Whisparr helps, so a marked field would send the user to the wrong place.
test("a Whisparr that is too old marks no field", () =>
  expect(
    invalidFieldOf({
      kind: "answered",
      sent: { body: { address: WHISPARR, apiKey: "typed" } },
      answer: { ...CONNECTED, kind: "versionTooOld" },
    }),
  ).toBeNull());

describe("a test that runs", () =>
  it.each([
    ["the address it sent", "http://typed:6969", "Testing http://typed:6969."],
    ["the stored address where it sent none", null, "Testing http://stored:6969."],
  ])("names %s", (_named, address, sentence) =>
    expect(
      testOutcome(
        { kind: "inFlight", sent: { body: { address, apiKey: null } } },
        "http://stored:6969",
      ),
    ).toEqual({ mark: "busy", sentence }),
  ));

describe("why Test cannot be pressed", () => {
  const READY = {
    running: false,
    address: "http://whisparr:6969",
    apiKey: "typed",
    testsStored: false,
  } as const;

  it("offers the press where the pair is complete", () =>
    expect(testUnavailability(READY)).toBeNull());

  it("names the test still running before it looks at the pair", () =>
    expect(testUnavailability({ ...READY, running: true, address: "" })).toBe(
      TEST_IS_STILL_RUNNING,
    ));

  it("asks for an address that is blank or space alone", () => {
    for (const address of ["", "   "]) {
      expect(testUnavailability({ ...READY, address })).toBe(CONNECT_NEEDS_AN_ADDRESS_FIRST);
    }
  });

  // A stored key cannot be sent back, so only a test of the stored connection needs no typed one.
  it("asks for a key only where the test does not ask about the stored connection", () => {
    expect(testUnavailability({ ...READY, apiKey: "" })).toBe(CONNECT_NEEDS_A_KEY_FOR_THIS_ADDRESS);
    expect(testUnavailability({ ...READY, apiKey: "", testsStored: true })).toBeNull();
  });
});
