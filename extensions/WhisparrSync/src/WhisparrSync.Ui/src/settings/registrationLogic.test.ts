import { describe, expect, it } from "vitest";

import { callbackView } from "../common/lib/testAnswers";
import { deriveAsyncRegionState } from "../common/ui/asyncRegionLogic";
import type { CallbackView, RegistrationStatus } from "../wire";
import {
  LESS_PRIVATE_FORM_NOTE,
  NOTHING_TO_REGISTER,
  REGISTRATION_IS_STILL_RUNNING,
  webhookReachedSentence,
} from "./settingsCopy";
import {
  describeRegistration,
  registerRefusal,
  registrationOutcome,
  registrationRead,
  shouldShowLessPrivateFormNote,
} from "./registrationLogic";

// Transcribed by hand from the C# enum. A list derived from the module under test would always agree.
const STATUSES: RegistrationStatus[] = ["notCheckedYet", "registered", "notRegistered"];

// The address shape the server builds, transcribed from CallbackAddress rather than read back off a
// response.
const HOST = "http://host.docker.internal:5073";
const ROUTE = "/api/extensions/com.alextomas955.whisparrsync/callback";
const REGISTERED = `${HOST}${ROUTE}`;

const NOW = Date.parse("2026-12-12T09:30:00Z");

function callback(overrides: Partial<CallbackView>): CallbackView {
  return callbackView({ status: "notCheckedYet", registeredAddress: REGISTERED, ...overrides });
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

describe("what the last registration came to", () => {
  const SENT = { body: { callbackAddress: null } };
  const RUNNING = { kind: "inFlight", sent: SENT } as const;
  const REFUSED = callback({ refusal: "Should not be empty" });
  const STORED = callback({ status: "registered" });

  it("says that Cove could not register it, whatever stopped the request", () => {
    const outcome = {
      kind: "error",
      sentence: "Cove could not register the webhook. Try again.",
    };
    expect(registrationOutcome({ kind: "unanswered", sent: SENT }, null, null)).toEqual(outcome);
    expect(
      registrationOutcome({ kind: "refused", sent: SENT, by: "permission" }, null, null),
    ).toEqual(outcome);
  });

  it("carries what Whisparr said, also while the next one runs", () => {
    const outcome = {
      kind: "error",
      sentence: "Whisparr refused the webhook. Whisparr said: Should not be empty",
    };
    const press = { kind: "answered", sent: SENT, answer: REFUSED } as const;
    expect(registrationOutcome(press, REFUSED, null)).toEqual(outcome);
    expect(registrationOutcome(RUNNING, REFUSED, null)).toEqual(outcome);
  });

  it("reads as a success with the address Whisparr reached", () => {
    expect(
      registrationOutcome({ kind: "answered", sent: SENT, answer: STORED }, STORED, HOST),
    ).toEqual({ kind: "success", sentence: webhookReachedSentence(HOST) });
  });

  it("says nothing before one ends, and nothing once its address no longer stands", () => {
    expect(registrationOutcome({ kind: "atRest" }, null, null)).toBeNull();
    expect(registrationOutcome(RUNNING, null, null)).toBeNull();
    expect(
      registrationOutcome({ kind: "answered", sent: SENT, answer: STORED }, STORED, null),
    ).toBeNull();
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
      sentence: "No import yet.",
      tone: "muted",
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
    ).toEqual({ sentence: "Last import: 10 min ago.", tone: "muted" });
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

  it("is reading before an answer arrives and failed when the read failed", () => {
    expect(registrationRead(null, false)).toEqual({
      reading: true,
      failed: false,
      hasContent: false,
    });
    expect(registrationRead(null, true)).toEqual({
      reading: false,
      failed: true,
      hasContent: false,
    });
  });

  // A re-read that fails while the answer is on screen must reach the state machine as a failure,
  // or the outage is never raised and the stale answer stands unmarked.
  it("carries a failed re-read through when there is content to keep", () => {
    const read = registrationRead(callback({ status: "registered" }), true);

    expect(read).toEqual({ reading: false, failed: true, hasContent: true });
    expect(deriveAsyncRegionState(read)).toEqual({ status: "content", outage: true });
  });

  // The control on the assertion above. With nothing to keep, a failed re-read must not become a
  // failure state: the failure branch would replace the genuine zero with an error.
  it("does not turn a failed re-read into a failure when there is nothing to keep", () => {
    const read = registrationRead(callback({ status: "notCheckedYet" }), true);

    expect(read).toEqual({ reading: false, failed: false, hasContent: false });
    expect(deriveAsyncRegionState(read)).toEqual({ status: "empty", outage: false });
  });
});

describe("whether the callback can be registered", () => {
  const AT_REST = {
    connectionReason: null,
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

  it("asks for no address when Cove looks for one itself", () => {
    expect(registerRefusal({ ...AT_REST, address: null })).toBeNull();
  });

  it("states a failed connection check over every other reason", () => {
    const connectionReason = "Whisparr Sync setup is not finished.";
    expect(
      registerRefusal({
        connectionReason,
        registering: true,
        address: "",
      }),
    ).toBe(connectionReason);
  });
});
