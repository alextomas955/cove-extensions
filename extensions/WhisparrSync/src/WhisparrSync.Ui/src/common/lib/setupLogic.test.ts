import { describe, expect, it } from "vitest";

import { connectionBlockReason, setupBlockReason } from "./setupLogic";
import { SETUP_READY, setupFailing } from "./testAnswers";

// Copied from the copy table, so a reason naming the wrong check reads differently.
const CONNECTION_FAILED =
  "Whisparr is not connected. Connect it in Settings → Extensions → Whisparr Sync.";
const KEY_FAILED =
  "Whisparr refused the API key. Copy the key from Whisparr's Settings → General into Settings → Extensions → Whisparr Sync.";
const WEBHOOK_FAILED =
  "Whisparr Sync setup is not finished. The Import webhook check failed. Finish the setup in Settings → Extensions → Whisparr Sync.";

const CALLBACK_ONLY = setupFailing({
  kind: "callback",
  subject: null,
  reason: "notRegistered",
  agreement: null,
});
const RENAMING_FAILED =
  "Whisparr Sync setup is not finished. The File renaming check failed. Finish the setup in Settings → Extensions → Whisparr Sync.";

const RENAMING_THEN_CALLBACK = {
  ...CALLBACK_ONLY,
  items: CALLBACK_ONLY.items.map((item) =>
    item.kind === "renaming"
      ? { ...item, state: "failed" as const, reason: "renameFoldersOn" as const }
      : item,
  ),
};
const RENAMING_ONLY = setupFailing({
  kind: "renaming",
  subject: null,
  reason: "renameFoldersOn",
  agreement: null,
});
const CONNECTION = setupFailing({
  kind: "connection",
  subject: null,
  reason: "notConfigured",
  agreement: null,
});
const KEY_REJECTED = setupFailing({
  kind: "connection",
  subject: null,
  reason: "keyRejected",
  agreement: null,
});

const UNREACHABLE = setupFailing({
  kind: "connection",
  subject: null,
  reason: "unreachable",
  agreement: null,
});

describe("the reason a control that changes Whisparr states", () => {
  it("states none once every check passed", () => {
    expect(setupBlockReason({ view: SETUP_READY, failed: false, refused: false })).toBeNull();
  });

  it("names the check of the current setup step", () => {
    expect(setupBlockReason({ view: CALLBACK_ONLY, failed: false, refused: false })).toBe(
      WEBHOOK_FAILED,
    );
    expect(setupBlockReason({ view: CONNECTION, failed: false, refused: false })).toBe(
      CONNECTION_FAILED,
    );
    expect(setupBlockReason({ view: KEY_REJECTED, failed: false, refused: false })).toBe(
      KEY_FAILED,
    );
    expect(setupBlockReason({ view: UNREACHABLE, failed: false, refused: false })).toBe(
      "Cove could not reach Whisparr. Check that Whisparr is running.",
    );
    expect(setupBlockReason({ view: RENAMING_ONLY, failed: false, refused: false })).toBe(
      RENAMING_FAILED,
    );
    expect(setupBlockReason({ view: RENAMING_THEN_CALLBACK, failed: false, refused: false })).toBe(
      WEBHOOK_FAILED,
    );
  });

  // Nothing yet says a check passed, so the controls wait rather than offer a press the server
  // may refuse.
  it("waits while the setup is unread, and says so when the read failed", () => {
    expect(setupBlockReason({ view: null, failed: false, refused: false })).toBe(
      "Checking the Whisparr Sync setup",
    );
    expect(setupBlockReason({ view: null, failed: true, refused: false })).toBe(
      "Cove could not check the Whisparr Sync setup. Reload the page.",
    );
  });

  // The query keeps its last answer after a later read fails.
  it("holds the controls when a read fails after a ready answer", () => {
    expect(setupBlockReason({ view: SETUP_READY, failed: true, refused: false })).toBe(
      "Cove could not check the Whisparr Sync setup. Reload the page.",
    );
  });
});

describe("the reason the webhook registration states", () => {
  // Registering is how the webhook check comes to pass, so its own failure must not stop it.
  it("states none while only a later check fails", () => {
    expect(
      connectionBlockReason({ view: CALLBACK_ONLY, failed: false, refused: false }),
    ).toBeNull();
  });

  it("names the connection check when it failed", () => {
    expect(connectionBlockReason({ view: CONNECTION, failed: false, refused: false })).toBe(
      "Unavailable until the Whisparr connection check passes.",
    );
  });

  it("waits while the setup is unread", () => {
    expect(connectionBlockReason({ view: null, failed: false, refused: false })).toBe(
      "Checking the Whisparr Sync setup",
    );
  });

  it("holds the registration when a read fails after an answer", () => {
    expect(connectionBlockReason({ view: CALLBACK_ONLY, failed: true, refused: false })).toBe(
      "Cove could not check the Whisparr Sync setup. Select Check again.",
    );
  });
});
