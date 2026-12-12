import { describe, expect, it } from "vitest";

import type { CallbackView, RegistrationStatus } from "../wire";
import {
  LESS_PRIVATE_FORM_NOTE,
  NOTHING_TO_REGISTER,
  REGISTRATION_IS_STILL_RUNNING,
} from "./settingsCopy";
import {
  callbackAddressIsLocal,
  describeRegistration,
  registerRefusal,
  registrationRead,
  shouldShowLessPrivateFormNote,
} from "./registrationLogic";

// Transcribed by hand from the C# enum. A list derived from the module under test would always agree.
const STATUSES: RegistrationStatus[] = ["notCheckedYet", "registered", "notRegistered"];

// The address shapes the server builds, secret parameter name included, transcribed from
// CallbackAddress rather than read back off a response.
const HOST = "http://host.docker.internal:5073";
const ROUTE = "/api/extensions/com.alextomas955.whisparrsync/callback";
const COPYABLE = `${HOST}${ROUTE}?s=6d1f3a9c88b24e07`;
const REGISTERED = `${HOST}${ROUTE}`;

const NOW = Date.parse("2026-12-12T09:30:00Z");

function callback(overrides: Partial<CallbackView>): CallbackView {
  return {
    status: "notCheckedYet",
    copyableAddress: COPYABLE,
    registeredAddress: REGISTERED,
    lastEventSecretPosition: null,
    lastImportAtUtc: null,
    refusal: null,
    // A Cove registering would not lock down. The tests below set this false for the refusal case.
    registrationIsSafe: true,
    ...overrides,
  };
}

describe("the three status values", () => {
  it("each read as a sentence with something in it, and no two the same", () => {
    const sentences = STATUSES.map(
      (status) => describeRegistration(callback({ status }), NOW).sentence,
    );

    for (const sentence of sentences) {
      expect(sentence.trim()).not.toBe("");
    }
    expect(new Set(sentences).size).toBe(STATUSES.length);
  });

  // "Not looked yet" and "not there" send a user somewhere different.
  it("never lets the never-checked value read as not-registered", () => {
    const neverChecked = describeRegistration(callback({ status: "notCheckedYet" }), NOW);
    const absent = describeRegistration(callback({ status: "notRegistered" }), NOW);

    expect(neverChecked.sentence).not.toBe(absent.sentence);
  });
});

describe("registered with no import arriving", () => {
  // Whisparr's test of the address arrives and records a position, and it is not an import.
  it("reads as no import yet after a test delivery alone", () => {
    expect(
      describeRegistration(
        callback({ status: "registered", lastEventSecretPosition: "outOfBand" }),
        NOW,
      ),
    ).toEqual({
      sentence: "Registered, but no import has reached Cove through it yet.",
      tone: "warning",
    });
  });

  it("names how long ago the last import arrived", () => {
    expect(
      describeRegistration(
        callback({
          status: "registered",
          lastEventSecretPosition: "outOfBand",
          lastImportAtUtc: "2026-12-12T09:20:00Z",
        }),
        NOW,
      ),
    ).toEqual({ sentence: "Registered. Last import: 10 min ago.", tone: "success" });
  });
});

describe("the standing note about the less private form", () => {
  it("is visible while deliveries carry the secret in the address", () => {
    expect(
      shouldShowLessPrivateFormNote(
        callback({ status: "registered", lastEventSecretPosition: "address" }),
      ),
    ).toBe(true);
  });

  it("is invisible once a delivery has carried the secret out of band", () => {
    expect(
      shouldShowLessPrivateFormNote(
        callback({ status: "registered", lastEventSecretPosition: "outOfBand" }),
      ),
    ).toBe(false);
  });

  // Before any delivery there is no evidence of the fact the note reports.
  it("is invisible before any delivery has arrived", () => {
    expect(
      shouldShowLessPrivateFormNote(
        callback({ status: "registered", lastEventSecretPosition: null }),
      ),
    ).toBe(false);
  });

  // The note clears itself, so a dismissal would only hide a fact that is still true.
  it("offers no dismissal in its own wording", () => {
    const lowered = LESS_PRIVATE_FORM_NOTE.toLowerCase();
    for (const forbidden of ["dismiss", "hide", "don't show", "do not show"]) {
      expect(lowered, forbidden).not.toContain(forbidden);
    }
  });
});

describe("the four-way read the status renders through", () => {
  // Never-checked is the genuine zero. It is not an answer saying the callback is absent.
  it("treats a never-checked answer as the genuine zero and any other as content", () => {
    expect(registrationRead(callback({ status: "notCheckedYet" }), false).hasContent).toBe(false);
    expect(registrationRead(callback({ status: "notRegistered" }), false).hasContent).toBe(true);
    expect(registrationRead(callback({ status: "registered" }), false).hasContent).toBe(true);
  });
});

describe("whether the callback can be registered", () => {
  const AT_REST = {
    connectionReason: null,
    sharedReason: null,
    registering: false,
    address: "http://cove:5073/x",
  };

  // Whether the host locks down turns on the address Whisparr calls, where the call comes from and
  // the host's own trusted-host list. None of that is readable here, so the risk is stated on the
  // page and the press stays available: refusing on it blocked setups the host would have allowed.
  it("never refuses the press over what this Cove might do to itself", () => {
    expect(registerRefusal(AT_REST)).toBeNull();
  });

  it("states a reason that does stop the press", () => {
    expect(registerRefusal({ ...AT_REST, registering: true })).toBe(REGISTRATION_IS_STILL_RUNNING);
    expect(registerRefusal({ ...AT_REST, address: "  " })).toBe(NOTHING_TO_REGISTER);
  });

  it("states a failed connection check over every other reason", () => {
    const connectionReason = "Whisparr Sync is not set up.";
    expect(
      registerRefusal({
        connectionReason,
        sharedReason: "Cove could not read the stored connection.",
        registering: true,
        address: "",
      }),
    ).toBe(connectionReason);
  });
});

describe("whether the callback address names this machine", () => {
  it.each([
    ["http://localhost:5073/api/extensions/x/callback", true],
    ["http://LOCALHOST:5073", true],
    ["http://127.0.0.1:5073/cove", true],
    ["http://[::1]:5073", true],
    ["http://host.docker.internal:5073", false],
    ["http://127.example.com:5073", false],
    ["http://cove:5073", false],
    ["not an address", false],
  ])("%s reads as %s", (address, local) => {
    expect(callbackAddressIsLocal(address)).toBe(local);
  });
});
