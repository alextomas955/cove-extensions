// @vitest-environment jsdom
import { afterEach, beforeEach, expect, test, vi } from "vitest";
import { cleanup, render, screen } from "@testing-library/react";
import userEvent, { type UserEvent } from "@testing-library/user-event";

import { callsTo, onRoute, resetHost } from "../common/lib/testHost";
import { withQueryClient } from "../common/lib/testQueryClient";
import { answerSetup } from "../common/lib/testSetup";
import type {
  CallbackView,
  FolderAgreementView,
  ImportBannerView,
  SyncPreviewRead,
  WhisparrHealthView,
  WhisparrSyncSettingsView,
} from "../wire";

vi.mock("@cove/runtime/api", () => import("../common/lib/testHost"));

const { WhisparrSyncPage } = await import("./WhisparrSyncPage");

const STORED: WhisparrSyncSettingsView = {
  upgradeBehavior: "add",
  webAddress: "",
  linkAfterScan: false,
  connection: {
    address: "http://whisparr:6969",
    keyIsSet: true,
    recordedVersion: null,
    versionVerifiedAtUtc: null,
    lastReachableAtUtc: null,
  },
};

const CALLBACK: CallbackView = {
  status: "registered",
  secretHeader: "X-Cove-Whisparr-Sync-Secret",
  secret: "secret",
  registeredAddress: "http://cove:5073/api/extensions/whisparrsync/callback",
  lastEventSecretPosition: "outOfBand",
  lastImportAtUtc: null,
  refusal: null,
  registrationIsSafe: true,
};

beforeEach(() => {
  resetHost();
  answerSetup();
  onRoute("GET", "settings", STORED);
  onRoute("PUT", "settings", STORED);
  onRoute("GET", "callback/status", CALLBACK);
  onRoute("GET", "whisparr-health", { outcome: "read", messages: [] } satisfies WhisparrHealthView);
  onRoute("GET", "addressing/folder-mappings", { roots: [] } satisfies FolderAgreementView);
  onRoute("GET", "import/banner", {
    roots: [],
    recordsContained: 0,
    lastContainedAtUtc: null,
  } satisfies ImportBannerView);
  onRoute("GET", "sync/preview", {
    view: null,
    refusal: "none",
    syncRunning: false,
    recountFailed: false,
    lastSyncedAt: null,
  } satisfies SyncPreviewRead);
});

afterEach(cleanup);

async function openPage(): Promise<UserEvent> {
  render(withQueryClient(<WhisparrSyncPage />));
  await screen.findByDisplayValue("http://whisparr:6969");
  return userEvent.setup();
}

async function retypeAddress(user: UserEvent) {
  const address = screen.getByLabelText("Whisparr address");
  await user.clear(address);
  await user.type(address, "http://moved:6969");
}

const NOTHING_ELSE = {
  connection: null,
  upgradeBehavior: null,
  webAddress: null,
  linkAfterScan: null,
};

test.each([
  {
    edited: "a typed key",
    edit: (user: UserEvent) => user.type(screen.getByLabelText("API key"), "new-key"),
    named: "The API key is not saved yet.",
    sent: {
      ...NOTHING_ELSE,
      connection: { address: "http://whisparr:6969", keyWrite: "replace", apiKey: "new-key" },
    },
  },
  {
    edited: "an address with the key field blank",
    edit: retypeAddress,
    named: "The Whisparr address is not saved yet.",
    sent: {
      ...NOTHING_ELSE,
      connection: { address: "http://moved:6969", keyWrite: "keep", apiKey: null },
    },
  },
  {
    edited: "the replacement behaviour",
    edit: (user: UserEvent) =>
      user.selectOptions(screen.getByLabelText("Replacement files"), "replace"),
    named: "The replacement-file behaviour is not saved yet.",
    sent: { ...NOTHING_ELSE, upgradeBehavior: "replace" },
  },
])("the save bar names $edited and saves only that", async ({ edit, named, sent }) => {
  const user = await openPage();
  expect(screen.queryByRole("button", { name: "Save changes" })).toBeNull();

  await edit(user);
  expect(screen.getByText(named)).not.toBeNull();
  await user.click(screen.getByRole("button", { name: "Save changes" }));

  expect(await screen.findByText("Settings saved.")).not.toBeNull();
  expect(callsTo("PUT", "settings").map((call) => call.body)).toEqual([sent]);
});

test("discarding puts the stored address back and takes the save bar away", async () => {
  const user = await openPage();

  await retypeAddress(user);
  await user.click(screen.getByRole("button", { name: "Discard" }));

  expect(screen.getByLabelText<HTMLInputElement>("Whisparr address").value).toBe(
    "http://whisparr:6969",
  );
  expect(screen.queryByRole("button", { name: "Save changes" })).toBeNull();
});
