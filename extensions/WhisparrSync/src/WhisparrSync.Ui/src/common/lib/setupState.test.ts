import { ApiError } from "@cove-extensions/ui-shared/extensionRequest";
import { describe, expect, it } from "vitest";

import type { SetupCheckKind, SetupFailureReason } from "../../wire";
import { setupStateOf } from "./setupState";
import { SETUP_READY, setupFailing } from "./testAnswers";

const failing = (kind: SetupCheckKind, reason: SetupFailureReason) =>
  setupFailing({ kind, reason });

const CALLBACK_ONLY = failing("callback", "notRegistered");
const RENAMING_THEN_CALLBACK = {
  ...CALLBACK_ONLY,
  items: CALLBACK_ONLY.items.map((item) =>
    item.kind === "renaming"
      ? { ...item, state: "failed" as const, reason: "renameFoldersOn" as const }
      : item,
  ),
};

const NO_ANSWER = new Error("no answer");

const WEBHOOK_FAILED =
  "Whisparr Sync setup is not finished. The Import webhook check failed. Finish the setup in Settings → Extensions → Whisparr Sync.";

describe("the reason a control that changes Whisparr states", () => {
  it("states none once every check passed", () =>
    expect(setupStateOf(SETUP_READY, null)).toMatchObject({ kind: "ready", sentence: null }));

  it.each([
    [CALLBACK_ONLY, "callback", "notRegistered", WEBHOOK_FAILED],
    [
      failing("connection", "notConfigured"),
      "connection",
      "notConfigured",
      "Whisparr is not connected. Connect it in Settings → Extensions → Whisparr Sync.",
    ],
    [
      failing("connection", "keyRejected"),
      "connection",
      "keyRejected",
      "Whisparr refused the API key. Copy the key from Whisparr's Settings → General into Settings → Extensions → Whisparr Sync.",
    ],
    [
      failing("connection", "unreachable"),
      "connection",
      "unreachable",
      "Cove could not reach Whisparr. Check that Whisparr is running.",
    ],
    [
      failing("connection", "versionTooOld"),
      "connection",
      "versionTooOld",
      "Whisparr is too old for Whisparr Sync. Update Whisparr to its newest develop version.",
    ],
    [
      failing("renaming", "renameFoldersOn"),
      "renaming",
      "renameFoldersOn",
      "Whisparr Sync setup is not finished. The File renaming check failed. Finish the setup in Settings → Extensions → Whisparr Sync.",
    ],
    [RENAMING_THEN_CALLBACK, "callback", "notRegistered", WEBHOOK_FAILED],
  ])("names the check of the current setup step", (view, check, reason, sentence) =>
    expect(setupStateOf(view, null)).toEqual({ kind: "failed", check, reason, sentence }),
  );

  // Nothing yet says a check passed, so the server may refuse a press.
  it("waits while the setup is unread, and says so when the read failed", () => {
    expect(setupStateOf(undefined, null)).toEqual({
      kind: "checking",
      sentence: "Checking the Whisparr Sync setup",
    });
    expect(setupStateOf(undefined, NO_ANSWER)).toEqual({
      kind: "unread",
      sentence: "Cove could not check the Whisparr Sync setup. Reload the page.",
    });
  });

  // The query keeps its last answer after a later read fails.
  it("holds the controls when a read fails after a ready answer", () =>
    expect(setupStateOf(SETUP_READY, NO_ANSWER).sentence).toBe(
      "Cove could not check the Whisparr Sync setup. Reload the page.",
    ));

  it("names the permission when Cove refused the read, also beside a ready answer", () =>
    expect(setupStateOf(SETUP_READY, new ApiError(403, "", "setup"))).toEqual({
      kind: "notPermitted",
      sentence:
        "Your Cove account cannot read the Whisparr Sync setup. It needs the Videos view permission.",
    }));
});
