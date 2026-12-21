// @vitest-environment jsdom
import { afterEach, beforeEach, expect, test, vi } from "vitest";
import { cleanup, render, screen, waitFor, within } from "@testing-library/react";
import userEvent, { type UserEvent } from "@testing-library/user-event";

import { callsTo, jsonResponse, onRoute, resetHost } from "../common/lib/testHost";
import { viewOf as bannerOf, lineFor as bannerLineFor } from "../common/lib/testImportBanner";
import { createTestQueryClient, withQueryClient } from "../common/lib/testQueryClient";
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
  coveAddress: "http://cove:5073",
  unreached: [],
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

// The innermost elements whose text starts with the key refusal, so a sentence drawn with a link
// inside it is still found once.
const keyRefusals = () =>
  screen.queryAllByText(
    (_, element) =>
      element !== null &&
      element.textContent.startsWith("Whisparr refused the API key.") &&
      ![...element.children].some((child) =>
        child.textContent.startsWith("Whisparr refused the API key."),
      ),
  );

// The options row named by its title, which its accessible name starts with.
const optionsRow = (title: string) =>
  screen.getByRole("button", { name: (name) => name.startsWith(title) });

async function openPage(): Promise<UserEvent> {
  render(withQueryClient(<WhisparrSyncPage />));
  await screen.findByRole("heading", { name: "Whisparr Sync is set up" });
  const user = userEvent.setup();
  await user.click(optionsRow("Connection"));
  return user;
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
    edit: async (user: UserEvent) => {
      await user.click(optionsRow("Imports and scans"));
      await user.click(screen.getByRole("radio", { name: "Keep only the new file" }));
    },
    named: '"When Whisparr replaces a file" is not saved yet.',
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

test("a closed options row shows what is stored, not an edit that is not saved or registered", async () => {
  const user = await openPage();

  await user.click(optionsRow("Imports and scans"));
  await user.click(screen.getByRole("radio", { name: "Keep only the new file" }));
  await user.click(screen.getByRole("switch", { name: "Link new files after each Cove scan" }));
  await user.click(optionsRow("Import webhook"));
  const callback = screen.getByLabelText("Webhook URL");
  await user.clear(callback);
  await user.type(callback, "http://elsewhere:5073/callback");

  expect(optionsRow("Imports and scans").textContent).toBe(
    "Imports and scansKeep both files. New files are not linked after a scan.",
  );
  expect(optionsRow("Import webhook").textContent).toBe(
    "Import webhookhttp://cove:5073/api/extensions/whisparrsync/callback",
  );
});

test("while Cove checks a saved connection again, its fields stay in the first step", async () => {
  answerSetup(
    setupFailing({ kind: "connection", subject: null, reason: "keyRejected", agreement: null }),
  );
  render(withQueryClient(<WhisparrSyncPage />));
  const user = userEvent.setup();
  await screen.findByLabelText("API key");
  const recheck = Promise.withResolvers<Response>();
  onRoute("GET", "setup", () => recheck.promise);

  await user.type(screen.getByLabelText("API key"), "the-right-key");
  await user.click(screen.getByRole("button", { name: "Save changes" }));
  await screen.findByText("Settings saved.");

  const status = screen.getByRole("region", { name: "Set up Whisparr Sync" });
  expect(within(status).getByText("Cove is checking the Whisparr Sync setup.")).toBeDefined();
  expect(screen.getByLabelText("API key")).toBeDefined();
  expect(
    screen.queryByRole("button", { name: (name) => name.startsWith("Connection") }),
  ).toBeNull();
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

test("a first run draws the files that did not arrive below the setup card", async () => {
  onRoute("GET", "settings", NOTHING_STORED);
  onRoute("GET", "import/banner", bannerOf(bannerLineFor("/media", 2, 1)));
  render(withQueryClient(<WhisparrSyncPage />));
  await screen.findByRole("heading", {
    name: "Some files Whisparr imported are not in your Cove library",
  });

  expect(
    screen.getAllByRole("heading", { level: 3 }).map((heading) => heading.textContent),
  ).toEqual(["Set up Whisparr Sync", "Some files Whisparr imported are not in your Cove library"]);
});

const SETTLED_FOLDER: FolderAgreementView = {
  roots: [{ root: "/media", mapping: "/data/media", refusal: null, pathsTried: [] }],
};

test.each([
  {
    state: "a ready setup",
    setup: null,
    cards: ["Whisparr Sync is set up", "Library sync", "Options"],
    rows: [
      "Connectionhttp://whisparr:6969",
      "Import webhookhttp://cove:5073/api/extensions/whisparrsync/callback",
      "Imports and scansKeep both files. New files are not linked after a scan.",
      "Folder paths in Whisparr1 folder.",
    ],
  },
  {
    state: "a failing connection",
    setup: setupFailing({
      kind: "connection",
      subject: null,
      reason: "keyRejected",
      agreement: null,
    }),
    cards: ["Set up Whisparr Sync", "Options"],
    rows: [
      "Import webhookhttp://cove:5073/api/extensions/whisparrsync/callback",
      "Imports and scansKeep both files. New files are not linked after a scan.",
    ],
  },
  {
    state: "a missing webhook",
    setup: setupFailing({
      kind: "callback",
      subject: null,
      reason: "notRegistered",
      agreement: null,
    }),
    cards: ["Set up Whisparr Sync", "Library sync", "Options"],
    rows: [
      "Connectionhttp://whisparr:6969",
      "Imports and scansKeep both files. New files are not linked after a scan.",
      "Folder paths in Whisparr1 folder.",
    ],
  },
  {
    state: "a setup read that failed",
    setup: () => jsonResponse({}, 500),
    cards: ["Set up Whisparr Sync", "Library sync", "Options"],
    rows: [
      "Connectionhttp://whisparr:6969",
      "Import webhookhttp://cove:5073/api/extensions/whisparrsync/callback",
      "Imports and scansKeep both files. New files are not linked after a scan.",
      "Folder paths in Whisparr1 folder.",
    ],
  },
])(
  "with $state the page draws its cards and options rows in order",
  async ({ setup, cards, rows }) => {
    if (setup !== null) onRoute("GET", "setup", setup);
    onRoute("GET", "addressing/folder-mappings", SETTLED_FOLDER);
    const client = createTestQueryClient();
    render(withQueryClient(<WhisparrSyncPage />, client));
    await screen.findByRole("heading", { name: cards[0] });
    await waitFor(() => {
      expect(client.isFetching()).toBe(0);
    });

    expect(
      screen.getAllByRole("heading", { level: 3 }).map((heading) => heading.textContent),
    ).toEqual(cards);
    expect(
      within(screen.getByRole("region", { name: "Options" }))
        .getAllByRole("button", { expanded: false })
        .map((row) => row.textContent),
    ).toEqual(rows);
  },
);

test("a first run asks for the connection in the first of three steps, and Connect stores the pair Whisparr answered", async () => {
  const answer = Promise.withResolvers<Response>();
  onRoute("POST", "connection/test", () => answer.promise);
  onRoute("PUT", "settings", () => {
    onRoute("GET", "settings", STORED);
    return jsonResponse(STORED);
  });

  await connect();

  expect(screen.getByRole("heading", { name: "Set up Whisparr Sync" })).toBeDefined();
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

  expect(await screen.findByText("Whisparr refused the API key.")).toBeDefined();
  expect(screen.getByRole("button", { name: "Connect" })).toBeDefined();
  expect(callsTo("PUT", "settings")).toEqual([]);
});

test("a first-run Connect whose save failed says so, and claims no connection", async () => {
  onRoute("POST", "connection/test", CONNECTED);
  onRoute("PUT", "settings", () => jsonResponse({ title: "Internal Server Error" }, 500));

  await connect();

  expect(
    await screen.findByText(
      "Whisparr answered, but Cove could not save the connection. Select Connect again.",
    ),
  ).toBeDefined();
  expect(screen.queryByText(/^Connected to Whisparr/)).toBeNull();
});

test("a first run states beside Connect why it cannot be pressed yet", async () => {
  onRoute("GET", "settings", NOTHING_STORED);
  render(withQueryClient(<WhisparrSyncPage />));
  const user = userEvent.setup();
  const reasonBeside = (reason: string) =>
    screen.queryByText(reason, { selector: '[aria-hidden="true"] > span' });

  await screen.findByLabelText("Whisparr address");
  expect(reasonBeside("Enter the Whisparr address first.")).not.toBeNull();

  await user.type(screen.getByLabelText("Whisparr address"), "http://whisparr:6969");
  expect(reasonBeside("Enter the Whisparr API key to test this address.")).not.toBeNull();

  await user.type(screen.getByLabelText("API key"), "the-key");
  expect(document.querySelector('[aria-hidden="true"] > span')).toBeNull();
});

test("a Test answer in the connection step is not stated a second time by the step", async () => {
  answerSetup(
    setupFailing({ kind: "connection", subject: null, reason: "keyRejected", agreement: null }),
  );
  onRoute("POST", "connection/test", { ...CONNECTED, kind: "keyRejected", version: null });
  render(withQueryClient(<WhisparrSyncPage />));
  const user = userEvent.setup();
  const generalLink = { name: /Whisparr's Settings → General/ };
  expect(await screen.findByRole("link", generalLink)).toBeDefined();
  expect(keyRefusals()).toHaveLength(1);

  await user.click(screen.getByRole("button", { name: "Test connection" }));

  // The step's reason carries the link, and the Test answer does not.
  await waitFor(() => {
    expect(screen.queryByRole("link", generalLink)).toBeNull();
  });
  expect(keyRefusals()).toHaveLength(1);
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

test("settings that could not be read draw no form over them, and Try again reads them again", async () => {
  onRoute("GET", "settings", () => Promise.reject(new Error("nothing answered")));
  render(withQueryClient(<WhisparrSyncPage />));
  const user = userEvent.setup();

  expect(await screen.findByText("Cove could not read the Whisparr Sync settings.")).toBeDefined();
  expect(screen.queryByRole("textbox")).toBeNull();

  onRoute("GET", "settings", STORED);
  await user.click(screen.getByRole("button", { name: "Try again" }));

  expect(await screen.findByRole("heading", { name: "Whisparr Sync is set up" })).toBeDefined();
});

test("a setup read Cove refused for want of a permission names it, and offers no Check again", async () => {
  onRoute("GET", "setup", () => jsonResponse({ code: "FORBIDDEN", missing: ["videos.read"] }, 403));
  render(withQueryClient(<WhisparrSyncPage />));
  const setupCard = await screen.findByRole("region", { name: "Set up Whisparr Sync" });
  const sentence =
    "Your Cove account cannot read the Whisparr Sync setup. It needs the Videos view permission.";

  expect((await within(setupCard).findByRole("alert")).textContent).toBe(sentence);
  expect(within(setupCard).queryByRole("button", { name: "Check again" })).toBeNull();
  expect(screen.getByRole("button", { name: `Count what would sync. ${sentence}` })).toBeDefined();
  expect(
    screen.getByRole("button", { name: `Sync library to Whisparr. ${sentence}` }),
  ).toBeDefined();
});

test("a missing webhook is registered from the step that asks for it", async () => {
  answerSetup(
    setupFailing({ kind: "callback", subject: null, reason: "notRegistered", agreement: null }),
  );
  render(withQueryClient(<WhisparrSyncPage />));

  const current = await screen.findByRole("listitem", { current: "step" });
  expect(
    within(current).getByRole("heading", { name: "Register the import webhook" }),
  ).toBeDefined();
  expect(within(current).getByRole("button", { name: "Register in Whisparr" })).toBeDefined();
  expect(screen.getAllByRole("button", { name: "Register in Whisparr" })).toHaveLength(1);
  expect(
    screen.queryByRole("button", { name: (name) => name.startsWith("Import webhook") }),
  ).toBeNull();
});

test("Whisparr's refusal of a registration stays on the page after the setup and the webhook status are read again, until the URL is edited", async () => {
  const notRegistered = setupFailing({
    kind: "callback",
    subject: null,
    reason: "notRegistered",
    agreement: null,
  });
  answerSetup(notRegistered);
  onRoute("GET", "callback/status", { ...CALLBACK, status: "notRegistered" });
  onRoute("POST", "callback/register", {
    ...CALLBACK,
    status: "notRegistered",
    refusal: "the write answered 500: Connection refused (localhost:5073)",
  } satisfies CallbackView);
  render(withQueryClient(<WhisparrSyncPage />));
  const user = userEvent.setup();
  const register = await screen.findByRole("button", { name: "Register in Whisparr" });
  answerSetup({ ...notRegistered, checkedAtUtc: "2026-12-01T09:05:00Z" });
  onRoute("GET", "callback/status", {
    ...CALLBACK,
    status: "notRegistered",
    registeredAddress: "http://cove.lan:5073/api/extensions/whisparrsync/callback",
  });

  await user.click(register);
  await screen.findByDisplayValue("http://cove.lan:5073/api/extensions/whisparrsync/callback");

  const refused =
    "Whisparr refused the webhook. Check the webhook URL. Whisparr said: the write answered 500: Connection refused (localhost:5073)";
  expect(screen.getByText(refused)).toBeDefined();

  await user.type(screen.getByLabelText("Webhook URL"), "x");
  expect(screen.queryByText(refused)).toBeNull();
});

test("a webhook URL Whisparr refused stays in the field, and the Import webhook row keeps the address Whisparr holds", async () => {
  onRoute("POST", "callback/register", {
    ...CALLBACK,
    status: "notRegistered",
    refusal: "the write answered 500: Connection refused (no-such-host:5073)",
  } satisfies CallbackView);
  const user = await openPage();
  await user.click(optionsRow("Import webhook"));
  const field = screen.getByLabelText<HTMLInputElement>("Webhook URL");
  await user.clear(field);
  await user.type(field, "http://no-such-host:5073/api/extensions/whisparrsync/callback");

  await user.click(screen.getByRole("button", { name: "Register again" }));

  expect(
    await screen.findByText(
      "Whisparr refused the webhook. Check the webhook URL. Whisparr said: the write answered 500: Connection refused (no-such-host:5073)",
    ),
  ).toBeDefined();
  expect(field.value).toBe("http://no-such-host:5073/api/extensions/whisparrsync/callback");
  await user.click(optionsRow("Import webhook"));
  expect(optionsRow("Import webhook").textContent).toBe(
    "Import webhookhttp://cove:5073/api/extensions/whisparrsync/callback",
  );
});

test("a folder whose path a root folder check asks for is listed with that check, and Options has no folders row", async () => {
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
  render(withQueryClient(<WhisparrSyncPage />));

  await screen.findByRole("heading", { name: "Set up Whisparr Sync" });
  const asked = await screen.findByRole("region", { name: "Folder paths in Whisparr" });
  expect(asked.textContent).toContain("/other");
  expect(asked.textContent).not.toContain("/media");
  expect(optionsRow("Connection")).toBeDefined();
  expect(
    screen.queryByRole("button", { name: (name) => name.startsWith("Folder paths in Whisparr") }),
  ).toBeNull();
});
