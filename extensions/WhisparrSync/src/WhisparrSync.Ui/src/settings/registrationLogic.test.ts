import { describe, expect, it } from "vitest";

import { callbackView } from "../common/lib/testAnswers";
import { deriveAsyncRegionState } from "../common/ui/asyncRegionLogic";
import type { CallbackView, RegistrationRefusal, RegistrationStatus } from "../wire";
import {
  NOTHING_TO_REGISTER,
  REGISTRATION_IS_STILL_RUNNING,
  webhookReachedSentence,
} from "./settingsCopy";
import {
  callsForByHand,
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
});

describe("what the last registration came to", () => {
  const SENT = { body: { callbackAddress: null } };
  const RUNNING = { kind: "inFlight", sent: SENT } as const;
  const refused = (refusal: Partial<RegistrationRefusal>) =>
    callback({
      refusal: { kind: "refused", whisparrSaid: null, keepsEarlierWebhook: false, ...refusal },
    });
  const STORED = callback({ status: "registered" });

  it("says that Cove could not register it where Cove did not take the press", () => {
    const press = { kind: "refused", sent: SENT, by: "permission" } as const;
    expect(registrationOutcome(press, null, null)).toEqual({
      kind: "error",
      sentence: "Cove could not register the webhook. Try again.",
    });
    expect(callsForByHand(press, null)).toBe(false);
  });

  // Whisparr can have the webhook, so the sentence does not say that Cove could not register it.
  it("says that the change did not finish where no answer came", () => {
    const press = { kind: "unanswered", sent: SENT } as const;
    expect(registrationOutcome(press, null, null)).toEqual({
      kind: "error",
      sentence: "Cove could not finish the change. Try again.",
    });
    expect(callsForByHand(press, null)).toBe(true);
  });

  it.each<
    [string, Partial<RegistrationRefusal>, "error" | "warning", sentence: string, byHand: boolean]
  >([
    [
      "the write got no answer",
      { kind: "notFinished" },
      "error",
      "Cove could not finish the change. Try again.",
      true,
    ],
    [
      "the list was not read after it",
      { kind: "notConfirmed" },
      "warning",
      "Whisparr accepted the webhook, but Cove could not confirm it. Try again.",
      true,
    ],
    [
      "the list does not hold it",
      { kind: "notKept" },
      "error",
      "Whisparr accepted the webhook, but did not keep it. Try again.",
      true,
    ],
    [
      "nothing was sent",
      { kind: "notSent" },
      "error",
      "Cove could not register the webhook. Try again.",
      false,
    ],
    [
      "Whisparr has no such kind of connection",
      { kind: "noWebhookOffered" },
      "error",
      "Whisparr does not offer a Webhook connection. Check Whisparr's Settings → Connect.",
      false,
    ],
    [
      "the name is in use",
      { kind: "nameInUse" },
      "error",
      'Whisparr already has a connection named "Cove Whisparr Sync". Remove it in Whisparr\'s Settings → Connect, then try again.',
      true,
    ],
    [
      "Whisparr refused it with a reason",
      { whisparrSaid: "database is locked" },
      "error",
      "Whisparr refused the webhook. Whisparr said: database is locked",
      true,
    ],
    [
      "Whisparr refused it without one",
      {},
      "error",
      "Whisparr refused the webhook. The reason is in Whisparr's System → Log Files.",
      true,
    ],
    [
      "Whisparr refused it with a reason and keeps the earlier one",
      { whisparrSaid: "database is locked", keepsEarlierWebhook: true },
      "error",
      "Whisparr refused the webhook and keeps the one it already has. Whisparr said: database is locked",
      true,
    ],
    [
      "Whisparr refused it without one and keeps the earlier one",
      { keepsEarlierWebhook: true },
      "error",
      "Whisparr refused the webhook and keeps the one it already has. The reason is in Whisparr's System → Log Files.",
      true,
    ],
  ])("says so when %s, also while the next one runs", (_, refusal, kind, sentence, byHand) => {
    const answer = refused(refusal);
    const press = { kind: "answered", sent: SENT, answer } as const;
    expect(registrationOutcome(press, answer, null)).toEqual({ kind, sentence });
    expect(registrationOutcome(RUNNING, answer, null)).toEqual({ kind, sentence });
    expect(callsForByHand(press, answer)).toBe(byHand);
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
