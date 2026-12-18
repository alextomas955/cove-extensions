import { describe, expect, it } from "vitest";

import { connectionBlockReason, setupBlockReason } from "./setupLogic";
import { SETUP_READY, setupFailing } from "./testSetup";

// Copied from the copy table, so a reason naming the wrong check reads differently.
const CONNECTION_FAILED =
  "Whisparr Sync is not set up. This check failed: Whisparr connection. Settings → Extensions → Whisparr Sync says what to change.";
const WEBHOOK_FAILED =
  "Whisparr Sync is not set up. This check failed: Import webhook. Settings → Extensions → Whisparr Sync says what to change.";

const CALLBACK_ONLY = setupFailing({
  kind: "callback",
  subject: null,
  reason: "notRegistered",
  agreement: null,
});
const RENAMING_FAILED =
  "Whisparr Sync is not set up. This check failed: File renaming. Settings → Extensions → Whisparr Sync says what to change.";

const RENAMING_THEN_CALLBACK = {
  ...CALLBACK_ONLY,
  items: CALLBACK_ONLY.items.map((item) =>
    item.kind === "renaming"
      ? { ...item, state: "failed" as const, reason: "renamingOn" as const }
      : item,
  ),
};
const RENAMING_ONLY = setupFailing({
  kind: "renaming",
  subject: null,
  reason: "renamingOn",
  agreement: null,
});
const CONNECTION = setupFailing({
  kind: "connection",
  subject: null,
  reason: "keyRejected",
  agreement: null,
});

describe("the reason a control that changes Whisparr states", () => {
  it("states none once every check passed", () => {
    expect(setupBlockReason({ view: SETUP_READY, failed: false })).toBeNull();
  });

  it("names the check of the current setup step", () => {
    expect(setupBlockReason({ view: CALLBACK_ONLY, failed: false })).toBe(WEBHOOK_FAILED);
    expect(setupBlockReason({ view: CONNECTION, failed: false })).toBe(CONNECTION_FAILED);
    expect(setupBlockReason({ view: RENAMING_ONLY, failed: false })).toBe(RENAMING_FAILED);
    expect(setupBlockReason({ view: RENAMING_THEN_CALLBACK, failed: false })).toBe(WEBHOOK_FAILED);
  });

  // Nothing yet says a check passed, so the controls wait rather than offer a press the server
  // may refuse.
  it("waits while the setup is unread, and says so when the read failed", () => {
    expect(setupBlockReason({ view: null, failed: false })).toBe(
      "Cove is checking the Whisparr Sync setup.",
    );
    expect(setupBlockReason({ view: null, failed: true })).toBe(
      "Cove couldn't check the Whisparr Sync setup. Try again shortly.",
    );
  });

  // The query keeps its last answer after a later read fails.
  it("holds the controls when a read fails after a ready answer", () => {
    expect(setupBlockReason({ view: SETUP_READY, failed: true })).toBe(
      "Cove couldn't check the Whisparr Sync setup. Try again shortly.",
    );
  });
});

describe("the reason the webhook registration states", () => {
  // Registering is how the webhook check comes to pass, so its own failure must not stop it.
  it("states none while only a later check fails", () => {
    expect(connectionBlockReason({ view: CALLBACK_ONLY, failed: false })).toBeNull();
  });

  it("names the connection check when it failed", () => {
    expect(connectionBlockReason({ view: CONNECTION, failed: false })).toBe(
      "Unavailable until the Whisparr connection check passes.",
    );
  });

  it("waits while the setup is unread", () => {
    expect(connectionBlockReason({ view: null, failed: false })).toBe(
      "Cove is checking the Whisparr Sync setup.",
    );
  });

  it("holds the registration when a read fails after an answer", () => {
    expect(connectionBlockReason({ view: CALLBACK_ONLY, failed: true })).toBe(
      "Cove couldn't check the Whisparr Sync setup. Try again shortly.",
    );
  });
});
