// @vitest-environment jsdom
import { afterEach, beforeEach, expect, test, vi } from "vitest";
import { cleanup, render, screen, waitFor, within } from "@testing-library/react";
import userEvent, { type UserEvent } from "@testing-library/user-event";

import { callsTo, jsonResponse, onRoute, resetHost } from "../common/lib/testHost";
import { withQueryClient } from "../common/lib/testQueryClient";
import { answerSetup, setupFailing } from "../common/lib/testSetup";
import type {
  CallbackView,
  ConnectionTestView,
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
      user.click(screen.getByRole("radio", { name: "Keep only the new file" })),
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

const NOTHING_STORED: WhisparrSyncSettingsView = {
  ...STORED,
  connection: { ...STORED.connection, address: "", keyIsSet: false },
};

const CONNECTED: ConnectionTestView = {
  kind: "connected",
  version: "3.4.0.1500",
  branch: null,
  otherApplication: null,
  address: "http://whisparr:6969",
  missingSetting: null,
};

async function connect() {
  onRoute("GET", "settings", NOTHING_STORED);
  render(withQueryClient(<WhisparrSyncPage />));
  const user = userEvent.setup();
  await user.type(await screen.findByLabelText("Whisparr address"), "http://whisparr:6969");
  await user.type(screen.getByLabelText("API key"), "the-key");
  await user.click(screen.getByRole("button", { name: "Connect" }));
}

test("a first run asks for the connection in the first of three steps, and Connect stores the pair Whisparr answered", async () => {
  const answer = Promise.withResolvers<Response>();
  onRoute("POST", "connection/test", () => answer.promise);
  onRoute("PUT", "settings", () => {
    onRoute("GET", "settings", STORED);
    return jsonResponse(STORED);
  });

  await connect();

  expect(screen.getByRole("heading", { name: "3 steps left" })).toBeDefined();
  const current = screen.getByRole("listitem", { current: "step" });
  expect(within(current).getByRole("heading", { name: "Connect to Whisparr" })).toBeDefined();
  expect(within(current).getByLabelText("Whisparr address")).toBeDefined();
  expect(screen.getByRole("heading", { name: "Register the import webhook" })).toBeDefined();
  expect(screen.queryByText("Key is set")).toBeNull();
  // An edit made while the pair is tested would be lost to the save that follows.
  expect(screen.getByLabelText("Whisparr address").matches(":disabled")).toBe(true);
  onRoute("POST", "connection/test", CONNECTED);
  answer.resolve(jsonResponse(CONNECTED));

  expect(await screen.findByRole("heading", { name: "Whisparr Sync is set up" })).toBeDefined();
  expect(screen.queryByRole("button", { name: "Connect" })).toBeNull();
  expect(callsTo("PUT", "settings").map((call) => call.body)).toEqual([
    {
      ...NOTHING_ELSE,
      connection: { address: "http://whisparr:6969", keyWrite: "replace", apiKey: "the-key" },
    },
  ]);
  // Only a test of the stored connection records the version.
  await waitFor(() => {
    expect(callsTo("POST", "connection/test").map((call) => call.body)).toEqual([
      { address: "http://whisparr:6969", apiKey: "the-key" },
      { address: null, apiKey: null },
    ]);
  });
});

test("a pair Whisparr turned down on a first run is not stored", async () => {
  onRoute("POST", "connection/test", { ...CONNECTED, kind: "keyRejected", version: null });

  await connect();

  expect(
    await screen.findByText("Whisparr turned that API key down. Check the key and try again."),
  ).toBeDefined();
  expect(screen.getByRole("button", { name: "Connect" })).toBeDefined();
  expect(callsTo("PUT", "settings")).toEqual([]);
});

test("clearing the stored key returns to a first run that claims no connection", async () => {
  onRoute("POST", "connection/test", CONNECTED);
  const user = await openPage();
  await user.click(screen.getByRole("button", { name: "Test connection" }));
  await screen.findByText(/^Connected to Whisparr/);
  onRoute("PUT", "settings", () => {
    const view = { ...STORED, connection: { ...STORED.connection, keyIsSet: false } };
    onRoute("GET", "settings", view);
    return jsonResponse(view);
  });

  await user.click(screen.getByRole("button", { name: "Clear stored key" }));
  await user.click(screen.getByRole("button", { name: "Save changes" }));

  expect(await screen.findByRole("button", { name: /^Connect/ })).toBeDefined();
  expect(screen.queryByText(/^Connected to Whisparr/)).toBeNull();
});

test("settings that could not be read draw no form over them", async () => {
  onRoute("GET", "settings", () => Promise.reject(new Error("nothing answered")));
  render(withQueryClient(<WhisparrSyncPage />));

  expect(
    await screen.findByText(
      "Cove could not read the Whisparr Sync settings. Reload the page to try again.",
    ),
  ).toBeDefined();
  expect(screen.queryByRole("textbox")).toBeNull();
});

test("a missing webhook is registered from the step that asks for it", async () => {
  answerSetup(
    setupFailing({ kind: "callback", subject: null, reason: "notRegistered", agreement: null }),
  );
  await openPage();

  await screen.findByRole("heading", { name: "2 steps left" });
  const current = screen.getByRole("listitem", { current: "step" });
  expect(
    within(current).getByRole("heading", { name: "Register the import webhook" }),
  ).toBeDefined();
  expect(within(current).getByRole("button", { name: "Register in Whisparr" })).toBeDefined();
  expect(screen.getAllByRole("button", { name: "Register in Whisparr" })).toHaveLength(1);
  expect(screen.queryByText("Webhook details")).toBeNull();
});

test("a folder whose path a root folder check asks for is listed once, with that check", async () => {
  answerSetup(
    setupFailing({
      kind: "rootFolders",
      subject: "/mnt/other",
      reason: "rootNotInCoveLibrary",
      agreement: "nothingResolved",
    }),
  );
  onRoute("GET", "addressing/folder-mappings", {
    roots: [
      { root: "/other", mapping: null, refusal: "nothingResolved", pathsTried: [] },
      { root: "/media", mapping: "/data/media", refusal: null, pathsTried: [] },
    ],
  } satisfies FolderAgreementView);
  await openPage();

  await screen.findByRole("heading", { name: "1 step left" });
  const [asked, settled] = await screen.findAllByText("Where Whisparr holds your folders");
  const block = (heading: HTMLElement) => heading.closest("section")?.textContent ?? "";
  expect(block(asked)).toContain("/other");
  expect(block(asked)).not.toContain("/media");
  expect(block(settled)).toContain("/media");
  expect(block(settled)).not.toContain("/other");
});
