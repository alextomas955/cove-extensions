// @vitest-environment jsdom
import { beforeEach, expect, test, vi } from "vitest";
import { act, cleanup, render, screen, waitFor, within } from "@testing-library/react";
import userEvent, { type UserEvent } from "@testing-library/user-event";

import { callsTo, errorAnswer, neverAnswers, onRoute, webPageAnswer } from "../common/lib/testHost";
import {
  bannerLineFor,
  bannerOf,
  callbackView,
  CONNECTED,
  NOTHING_COUNTED,
  NOTHING_WRITTEN,
  healthWarning,
  permissionDenial,
  qualityProfiles,
  savedAs,
  SETUP_READY,
  setupFailing,
  STORED_SETTINGS,
  stuckDownload,
  WHISPARR_VERSION,
} from "../common/lib/testAnswers";
import { createTestQueryClient, withQueryClient } from "@cove-extensions/ui-shared/testQueryClient";
import { answerCheckAgain, answerSettingsPage, answerSetup } from "../common/lib/testSetup";
import type {
  CallbackView,
  ConnectionTestView,
  FolderAgreementView,
  WhisparrSyncSettingsView,
} from "../wire";
import {
  whisparrSyncGetFolderMappingsQueryKey,
  whisparrSyncGetSettingsQueryKey,
  whisparrSyncGetSetupCheckQueryKey,
} from "../wire";
import { WAITING_HREF } from "../common/ui/copy";
import { QUESTIONED_LINKS_HREF } from "./useQuestionedLinkCount";
import { WhisparrSyncPage } from "./WhisparrSyncPage";

const CALLBACK = callbackView({
  coveAddress: "http://cove:5073",
  secretHeader: "X-Cove-Whisparr-Sync-Secret",
});

beforeEach(() => {
  answerSettingsPage();
  onRoute("PUT", "settings", savedAs(STORED_SETTINGS));
  onRoute("GET", "callback/status", CALLBACK);
});

// The innermost elements, so a sentence drawn with a link inside it is still found once.
const keyRefusals = () =>
  screen.queryAllByText(
    (_, element) =>
      element !== null &&
      element.textContent.startsWith("Whisparr refused the API key.") &&
      ![...element.children].some((child) =>
        child.textContent.startsWith("Whisparr refused the API key."),
      ),
  );

// As Cove's router does.
function goTo(href: string): void {
  act(() => {
    window.history.replaceState({}, "", href);
    window.dispatchEvent(new Event("cove-locationchange"));
  });
}

const connectionRows = () =>
  within(screen.getByRole("region", { name: "Connection" }))
    .getAllByRole("button")
    .map((button) => button.getAttribute("aria-label"));

async function openPage(): Promise<UserEvent> {
  render(withQueryClient(<WhisparrSyncPage />));
  await screen.findByRole("heading", { name: `Connected to Whisparr ${WHISPARR_VERSION}` });
  const user = userEvent.setup();
  await user.click(screen.getByRole("button", { name: "Change Whisparr address and API key" }));
  return user;
}

async function retypeAddress(user: UserEvent) {
  const address = screen.getByLabelText("Whisparr address");
  await user.clear(address);
  await user.type(address, "http://moved:6969");
}

test("the save bar names a typed key and saves only that", async () => {
  const user = await openPage();
  expect(screen.queryByRole("button", { name: "Save changes" })).toBeNull();

  await user.type(screen.getByLabelText("API key"), "new-key");
  expect(screen.getByText("The API key is not saved yet.")).not.toBeNull();
  await user.click(screen.getByRole("button", { name: "Save changes" }));

  expect(await screen.findByText("Settings saved.")).not.toBeNull();
  expect(callsTo("PUT", "settings").map((call) => call.body)).toEqual([
    {
      ...NOTHING_WRITTEN,
      connection: { address: "http://whisparr:6969", keyWrite: "replace", apiKey: "new-key" },
    },
  ]);
});

test("a save that failed says so, and the change stays ready to save", async () => {
  const user = await openPage();
  onRoute("PUT", "settings", errorAnswer(500));

  await user.click(screen.getByRole("radio", { name: "Keep only the new file" }));
  await user.click(screen.getByRole("button", { name: "Save changes" }));

  expect(await screen.findByText("Cove could not save the settings. Try again.")).toBeDefined();
  expect(screen.getByRole("button", { name: "Save changes" })).toBeDefined();
});

test("a changed address with the key field blank cannot be saved, and the bar says why", async () => {
  const user = await openPage();

  await retypeAddress(user);

  expect(
    screen.getByText("Enter the API key for the new Whisparr address, then save."),
  ).not.toBeNull();
  expect(screen.getByRole<HTMLButtonElement>("button", { name: "Save changes" }).disabled).toBe(
    true,
  );
});

const NEEDS_A_FULL_WEB_ADDRESS = "Enter the full Whisparr web address, with http:// or https://.";

test("a web address a browser cannot open cannot be saved, and the bar says why once the form is closed", async () => {
  const user = await openPage();

  await user.type(screen.getByLabelText("Whisparr web address"), "not an address");
  await user.click(screen.getByRole("button", { name: "Close Whisparr address and API key" }));

  expect(screen.getByText(NEEDS_A_FULL_WEB_ADDRESS)).toBeDefined();
  expect(screen.getByRole<HTMLButtonElement>("button", { name: "Save changes" }).disabled).toBe(
    true,
  );
});

test("Change opens the connection form at its first field, and Close keeps the stored address on the row", async () => {
  const user = await openPage();
  expect(document.activeElement).toBe(screen.getByLabelText("Whisparr address"));
  await retypeAddress(user);

  const close = screen.getByRole("button", {
    name: "Close Whisparr address and API key",
    expanded: true,
  });
  await user.click(close);

  expect(screen.queryByLabelText("Whisparr address")).toBeNull();
  expect(document.activeElement).toBe(
    screen.getByRole("button", { name: "Change Whisparr address and API key", expanded: false }),
  );
  expect(screen.getByText("http://whisparr:6969")).toBeDefined();
  expect(
    screen.getByText("Enter the API key for the new Whisparr address, then save."),
  ).toBeDefined();
});

test("the closed connection row says that a browser cannot open a container name, until a web address is entered", async () => {
  const warning =
    'Your browser probably cannot open http://whisparr:6969, so "Open in Whisparr" fails. Select Change, then enter a Whisparr web address, such as http://localhost:6969.';
  render(withQueryClient(<WhisparrSyncPage />));
  const user = userEvent.setup();
  expect(await screen.findByText(warning)).toBeDefined();

  await user.click(screen.getByRole("button", { name: "Change Whisparr address and API key" }));
  expect(screen.queryByText(warning)).toBeNull();
  await user.type(screen.getByLabelText("Whisparr web address"), "http://localhost:6969");
  await user.click(screen.getByRole("button", { name: "Close Whisparr address and API key" }));

  expect(screen.queryByText(warning)).toBeNull();
});

test("while Cove checks a saved connection again, its fields stay in the first step", async () => {
  answerSetup(setupFailing({ kind: "connection", reason: "keyRejected" }));
  render(withQueryClient(<WhisparrSyncPage />));
  const user = userEvent.setup();
  await screen.findByLabelText("API key");
  onRoute("GET", "setup", neverAnswers);

  await user.type(screen.getByLabelText("API key"), "the-right-key");
  await user.click(screen.getByRole("button", { name: "Save changes" }));
  await screen.findByText("Settings saved.");

  const status = screen.getByRole("region", { name: "Set up Whisparr Sync" });
  expect(within(status).getByText("Checking the Whisparr Sync setup")).toBeDefined();
  expect(screen.getByLabelText("API key")).toBeDefined();
  expect(screen.queryByRole("region", { name: "Connection" })).toBeNull();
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
  ...STORED_SETTINGS,
  connection: { ...STORED_SETTINGS.connection, address: "", keyIsSet: false },
};

function openFirstRun() {
  onRoute("GET", "settings", NOTHING_STORED);
  render(withQueryClient(<WhisparrSyncPage />));
}

async function connect() {
  const user = userEvent.setup();
  await user.type(await screen.findByLabelText("Whisparr address"), "http://whisparr:6969");
  await user.type(screen.getByLabelText("API key"), "the-key");
  await user.click(screen.getByRole("button", { name: "Connect" }));
}

test("a first run draws the bar below the setup card, and the page behind it asks no Whisparr", async () => {
  onRoute("GET", "settings", NOTHING_STORED);
  onRoute("GET", "waiting/count", { downloads: null, files: 2, hasUnlistedFiles: false });
  onRoute("GET", "import/banner", bannerOf(bannerLineFor("/media", 2, 2)));
  render(withQueryClient(<WhisparrSyncPage />));
  const bar = await screen.findByRole("region", { name: "2 things are waiting for you" });

  expect(bar.textContent).toContain("2 files not imported");
  expect(bar.textContent).not.toContain("Cove could not read");
  expect(
    screen.getAllByRole("heading", { level: 3 }).map((heading) => heading.textContent),
  ).toEqual(["Set up Whisparr Sync", "2 things are waiting for you"]);

  goTo(WAITING_HREF);
  expect(await screen.findByText("/media/0.mp4")).toBeDefined();
  expect(screen.queryByRole("region", { name: "Downloads that need a decision" })).toBeNull();
  expect(callsTo("GET", "downloads/stuck")).toEqual([]);
  goTo("/");
});

const SETTLED_FOLDER: FolderAgreementView = {
  roots: [
    {
      root: "/media",
      state: "found",
      instancePath: "/data/media",
      mapping: "/data/media",
      refusal: null,
      pathsTried: [],
    },
  ],
};

const EVERY_ROW = [
  "Change Whisparr address and API key",
  "Change Import webhook",
  "Show Library paths",
];

test.each([
  {
    state: "a ready setup",
    setup: null,
    cards: [
      `Connected to Whisparr ${WHISPARR_VERSION}`,
      "Settings",
      "Connection",
      "Pause downloads",
      "Library sync",
    ],
    rows: EVERY_ROW,
  },
  {
    state: "a failing connection",
    setup: setupFailing({ kind: "connection", reason: "keyRejected" }),
    cards: ["Whisparr Sync has stopped", "Settings"],
    rows: null,
  },
  {
    state: "a missing webhook",
    setup: setupFailing({ kind: "callback", reason: "notRegistered" }),
    cards: ["Set up Whisparr Sync", "Settings", "Connection", "Pause downloads", "Library sync"],
    rows: ["Change Whisparr address and API key", "Show Library paths"],
  },
  {
    state: "a setup read that failed",
    setup: errorAnswer(500),
    cards: ["Set up Whisparr Sync", "Settings", "Connection", "Pause downloads", "Library sync"],
    rows: EVERY_ROW,
  },
])("with $state the page draws its cards in order", async ({ setup, cards, rows }) => {
  if (setup !== null) onRoute("GET", "setup", setup);
  onRoute("GET", "addressing/folder-mappings", SETTLED_FOLDER);
  const client = createTestQueryClient();
  render(withQueryClient(<WhisparrSyncPage />, client));
  await screen.findByRole("heading", { name: cards[0] });
  await waitFor(() => expect(client.isFetching()).toBe(0));

  expect(
    screen.getAllByRole("heading", { level: 3 }).map((heading) => heading.textContent),
  ).toEqual(cards);
  if (rows === null) expect(screen.queryByRole("region", { name: "Connection" })).toBeNull();
  else expect(connectionRows()).toEqual(rows);
});

test("what waits stands above the status", async () => {
  onRoute("GET", "waiting/count", { downloads: 3, files: 6, hasUnlistedFiles: false });
  render(withQueryClient(<WhisparrSyncPage />));
  await screen.findByRole("heading", { name: `Connected to Whisparr ${WHISPARR_VERSION}` });

  expect(
    screen
      .getAllByRole("heading", { level: 3 })
      .slice(0, 2)
      .map((heading) => heading.textContent),
  ).toEqual(["9 things are waiting for you", `Connected to Whisparr ${WHISPARR_VERSION}`]);
});

test("a Cove settings page that a sentence names is a link", async () => {
  answerSetup(setupFailing({ kind: "metadataServer", reason: "noMetadataServer" }));
  render(withQueryClient(<WhisparrSyncPage />));

  const link = await screen.findByRole("link", {
    name: "Settings → Data Sources & Data → Metadata Servers",
  });
  expect(link.getAttribute("href")).toBe("/settings/data-sources/metadata-servers");
});

test("before the first library sync the status leads to the Library sync card", async () => {
  render(withQueryClient(<WhisparrSyncPage />));
  const user = userEvent.setup();

  await user.click(
    await screen.findByRole("link", { name: "add the scenes you have to Whisparr" }),
  );

  const card = screen.getByRole("region", { name: "Library sync" });
  expect(document.activeElement?.contains(card)).toBe(true);
  expect(document.activeElement).not.toBe(document.body);
});

test("once a library sync has run the status names no next step", async () => {
  onRoute("GET", "sync/preview", { ...NOTHING_COUNTED, lastSyncedAt: "2026-12-01T09:00:00Z" });
  render(withQueryClient(<WhisparrSyncPage />));

  expect(await screen.findByText("No import yet.")).toBeDefined();
  expect(screen.queryByText(/^Next:/)).toBeNull();
});

test("a first run asks for the connection in the first of three steps, and Connect stores the pair Whisparr answered and has Cove find the webhook address", async () => {
  const answer = Promise.withResolvers<ConnectionTestView>();
  onRoute("POST", "connection/test", () => answer.promise);
  onRoute("PUT", "settings", () => {
    onRoute("GET", "settings", STORED_SETTINGS);
    return savedAs(STORED_SETTINGS);
  });
  onRoute("POST", "callback/register", CALLBACK);
  openFirstRun();

  await connect();

  expect(screen.getByRole("heading", { name: "Set up Whisparr Sync" })).toBeDefined();
  const current = screen.getByRole("listitem", { current: "step" });
  expect(within(current).getByRole("heading", { name: "Connect to Whisparr" })).toBeDefined();
  expect(within(current).getByLabelText("Whisparr address")).toBeDefined();
  expect(
    screen.getByRole("heading", { name: "Let Whisparr tell Cove about downloads" }),
  ).toBeDefined();
  expect(screen.queryByText("Key stored")).toBeNull();
  // An edit made while the pair is tested would be lost to the save that follows.
  expect(screen.getByLabelText("Whisparr address").matches(":disabled")).toBe(true);
  onRoute("POST", "connection/test", CONNECTED);
  answer.resolve(CONNECTED);

  expect(
    await screen.findByRole("heading", { name: `Connected to Whisparr ${WHISPARR_VERSION}` }),
  ).toBeDefined();
  expect(screen.queryByRole("button", { name: "Connect" })).toBeNull();
  expect(callsTo("PUT", "settings").map((call) => call.body)).toEqual([
    {
      ...NOTHING_WRITTEN,
      connection: { address: "http://whisparr:6969", keyWrite: "replace", apiKey: "the-key" },
    },
  ]);
  // Only a test of the stored connection records the version.
  await waitFor(() =>
    expect(callsTo("POST", "connection/test").map((call) => call.body)).toEqual([
      { address: "http://whisparr:6969", apiKey: "the-key" },
      { address: null, apiKey: null },
    ]),
  );
  expect(callsTo("POST", "callback/register").map((call) => call.body)).toEqual([
    { callbackAddress: null },
  ]);
});

test("a first run where connecting can turn on Cove's sign-in says so above Connect, and Connect still finds the webhook address", async () => {
  onRoute("GET", "callback/status", {
    ...CALLBACK,
    status: "notCheckedYet",
    registrationIsSafe: false,
  });
  onRoute("POST", "connection/test", CONNECTED);
  onRoute("PUT", "settings", () => {
    onRoute("GET", "settings", STORED_SETTINGS);
    return savedAs(STORED_SETTINGS);
  });
  onRoute("POST", "callback/register", CALLBACK);
  openFirstRun();

  const current = await screen.findByRole("listitem", { current: "step" });
  expect(
    await within(current).findByText(
      "Connecting Whisparr to Cove can turn on Cove's sign-in. Cove then asks you to sign in, or to set a password if you have none.",
    ),
  ).toBeDefined();
  await connect();

  await waitFor(() =>
    expect(callsTo("POST", "callback/register").map((call) => call.body)).toEqual([
      { callbackAddress: null },
    ]),
  );
});

test("a first run whose webhook status was not read stores the pair and registers nothing", async () => {
  onRoute("GET", "callback/status", errorAnswer(500));
  onRoute("POST", "connection/test", CONNECTED);
  onRoute("PUT", "settings", () => {
    onRoute("GET", "settings", STORED_SETTINGS);
    return savedAs(STORED_SETTINGS);
  });
  openFirstRun();

  await connect();

  await waitFor(() => expect(callsTo("POST", "connection/test")).toHaveLength(2));
  expect(
    await screen.findByRole("heading", { name: `Connected to Whisparr ${WHISPARR_VERSION}` }),
  ).toBeDefined();
  expect(callsTo("POST", "callback/register")).toEqual([]);
});

test("a pair Whisparr turned down on a first run is not stored", async () => {
  onRoute("POST", "connection/test", { ...CONNECTED, kind: "keyRejected", version: null });
  openFirstRun();

  await connect();

  expect(await screen.findByText("Whisparr refused the API key.")).toBeDefined();
  expect(screen.getByRole("button", { name: "Connect" })).toBeDefined();
  expect(callsTo("PUT", "settings")).toEqual([]);
  expect(callsTo("POST", "callback/register")).toEqual([]);
});

test("a first-run Connect whose save failed says so, and claims no connection", async () => {
  onRoute("POST", "connection/test", CONNECTED);
  onRoute("PUT", "settings", errorAnswer(500));
  openFirstRun();

  await connect();

  expect(
    await screen.findByText(
      "Whisparr answered, but Cove could not save the connection. Select Connect again.",
    ),
  ).toBeDefined();
  expect(screen.queryByText(/^Connected to Whisparr/)).toBeNull();

  onRoute("POST", "connection/test", { ...CONNECTED, kind: "keyRejected", version: null });
  await userEvent.click(screen.getByRole("button", { name: "Connect" }));

  expect(await screen.findByText("Whisparr refused the API key.")).toBeDefined();
  expect(screen.queryByText(/could not save the connection/)).toBeNull();
});

test("a first run states beside Connect why it cannot be pressed yet", async () => {
  openFirstRun();
  const user = userEvent.setup();
  const reasonBeside = (reason: string) =>
    screen.queryByText(reason, { selector: '[aria-hidden="true"] > span' });

  await screen.findByLabelText("Whisparr address");
  expect(reasonBeside("Enter the Whisparr address first.")).not.toBeNull();

  await user.type(screen.getByLabelText("Whisparr address"), "http://whisparr:6969");
  expect(reasonBeside("Enter the Whisparr API key to test this address.")).not.toBeNull();

  await user.type(screen.getByLabelText("API key"), "the-key");
  expect(document.querySelector('[aria-hidden="true"] > span')).toBeNull();

  await user.type(screen.getByLabelText("Whisparr web address"), "whisparr.lan");
  expect(reasonBeside(NEEDS_A_FULL_WEB_ADDRESS)).not.toBeNull();
});

test("a Test answer in the connection step is not stated a second time by the step", async () => {
  answerSetup(setupFailing({ kind: "connection", reason: "keyRejected" }));
  onRoute("POST", "connection/test", { ...CONNECTED, kind: "keyRejected", version: null });
  render(withQueryClient(<WhisparrSyncPage />));
  const user = userEvent.setup();
  const generalLink = { name: /Whisparr's Settings → General/ };
  expect(await screen.findByRole("link", generalLink)).toBeDefined();
  expect(keyRefusals()).toHaveLength(1);

  await user.click(screen.getByRole("button", { name: "Test connection" }));

  // The step's reason carries the link, and the Test answer does not.
  await waitFor(() => expect(screen.queryByRole("link", generalLink)).toBeNull());
  expect(keyRefusals()).toHaveLength(1);

  // A new key retires the answer. The step's reason comes back and must not interrupt the typing.
  await user.type(screen.getByLabelText("API key"), "n");
  expect(screen.getByRole("link", generalLink)).toBeDefined();
  expect(screen.queryByRole("alert")).toBeNull();
});

test("a connection that fails after a test that connected says why", async () => {
  onRoute("POST", "connection/test", CONNECTED);
  const user = await openPage();
  await user.click(screen.getByRole("button", { name: "Test connection" }));
  await screen.findByText(`Connected to Whisparr ${WHISPARR_VERSION}.`);
  answerCheckAgain(setupFailing({ kind: "connection", reason: "unreachable" }));

  await user.click(screen.getByRole("button", { name: "Check again" }));

  expect(
    await screen.findByText("Whisparr did not answer at http://whisparr:6969.", { exact: false }),
  ).toBeDefined();
});

test("a connection that now fails for another reason than the last test says the new one", async () => {
  onRoute("POST", "connection/test", { ...CONNECTED, kind: "unreachable", version: null });
  const user = await openPage();
  await user.click(screen.getByRole("button", { name: "Test connection" }));
  await screen.findByText(/^Whisparr did not answer at/);
  answerCheckAgain(setupFailing({ kind: "connection", reason: "keyRejected" }));

  await user.click(screen.getByRole("button", { name: "Check again" }));

  expect(await screen.findByRole("link", { name: /Whisparr's Settings → General/ })).toBeDefined();
});

test("clearing the stored key returns to a first run that claims no connection", async () => {
  onRoute("POST", "connection/test", CONNECTED);
  const user = await openPage();
  await user.click(screen.getByRole("button", { name: "Test connection" }));
  await screen.findByText(`Connected to Whisparr ${WHISPARR_VERSION}.`);
  onRoute("PUT", "settings", () => {
    const view = {
      ...STORED_SETTINGS,
      connection: { ...STORED_SETTINGS.connection, keyIsSet: false },
    };
    onRoute("GET", "settings", view);
    return savedAs(view);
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

  onRoute("GET", "settings", STORED_SETTINGS);
  await user.click(screen.getByRole("button", { name: "Try again" }));

  expect(
    await screen.findByRole("heading", { name: `Connected to Whisparr ${WHISPARR_VERSION}` }),
  ).toBeDefined();
});

test("the page stays while a Cove that is starting answers with its own web page", async () => {
  const client = createTestQueryClient();
  render(withQueryClient(<WhisparrSyncPage />, client));
  await screen.findByRole("heading", { name: `Connected to Whisparr ${WHISPARR_VERSION}` });

  onRoute("GET", "settings", webPageAnswer());
  // The page draws a new answer in a later task than the one that brings it.
  await act(async () => {
    await client.refetchQueries({ queryKey: whisparrSyncGetSettingsQueryKey() });
    await new Promise((resolve) => setTimeout(resolve));
  });

  expect(callsTo("GET", "settings")).toHaveLength(2);
  expect(
    screen.getByRole("heading", { name: `Connected to Whisparr ${WHISPARR_VERSION}` }),
  ).toBeDefined();
});

test("the page asks for the setup again while Whisparr does not answer, and leaves it once it does", async () => {
  vi.useFakeTimers({ shouldAdvanceTime: true });
  answerSetup(setupFailing({ kind: "connection", reason: "unreachable" }));
  render(withQueryClient(<WhisparrSyncPage />));
  await screen.findByRole("heading", { name: "Connect to Whisparr" });

  answerSetup({ ...SETUP_READY, checkedAtUtc: "2026-12-01T10:00:00Z" });
  await act(() => vi.advanceTimersByTimeAsync(5_100));

  expect(
    await screen.findByRole("heading", { name: `Connected to Whisparr ${WHISPARR_VERSION}` }),
  ).toBeDefined();
  const asked = callsTo("GET", "setup").length;
  await act(() => vi.advanceTimersByTimeAsync(5 * 60_000));
  expect(callsTo("GET", "setup")).toHaveLength(asked);
});

test("a setup that could not be read keeps its sentence and the focus on Check again while it is asked for again", async () => {
  vi.useFakeTimers({ shouldAdvanceTime: true });
  onRoute("GET", "setup", errorAnswer(500));
  render(withQueryClient(<WhisparrSyncPage />));
  const alert = await screen.findByRole("alert");
  expect(alert.textContent).toBe(
    "Cove could not check the Whisparr Sync setup. Select Check again.",
  );
  const checkAgain = screen.getByRole("button", { name: "Check again" });
  checkAgain.focus();
  const asked = callsTo("GET", "setup").length;

  onRoute("GET", "setup", neverAnswers);
  await act(() => vi.advanceTimersByTimeAsync(5_100));

  expect(callsTo("GET", "setup")).toHaveLength(asked + 1);
  expect(screen.getByRole("alert")).toBe(alert);
  expect(document.activeElement).toBe(checkAgain);
});

test("a setup read Cove refused for want of a permission names it, and offers no Check again", async () => {
  onRoute("GET", "setup", errorAnswer(403, permissionDenial("videos.read")));
  render(withQueryClient(<WhisparrSyncPage />));
  const setupCard = await screen.findByRole("region", { name: "Set up Whisparr Sync" });
  const sentence =
    "Your Cove account cannot read the Whisparr Sync setup. It needs the Videos view permission.";

  expect((await within(setupCard).findByRole("alert")).textContent).toBe(sentence);
  expect(within(setupCard).queryByRole("button", { name: "Check again" })).toBeNull();
  expect(screen.getByRole("button", { name: `Count what would sync. ${sentence}` })).toBeDefined();
});

const WEBHOOK_MISSING = setupFailing({ kind: "callback", reason: "notRegistered" });

const RENAMING_ON = setupFailing({ kind: "renaming", reason: "renameFoldersOn" });

const BY_HAND = "Add the webhook in Whisparr yourself";

test("a missing webhook offers one control in the step that asks for it, and nothing to type", async () => {
  answerSetup(WEBHOOK_MISSING);
  onRoute("GET", "callback/status", { ...CALLBACK, status: "notRegistered" });
  render(withQueryClient(<WhisparrSyncPage />));

  const current = await screen.findByRole("listitem", { current: "step" });
  expect(
    within(current).getByRole("heading", { name: "Let Whisparr tell Cove about downloads" }),
  ).toBeDefined();
  expect(
    within(current).getByText(
      "When Whisparr finishes a download, it tells Cove. Cove then adds the file to your library.",
    ),
  ).toBeDefined();
  expect(within(current).getByRole("button", { name: "Connect Whisparr to Cove" })).toBeDefined();
  expect(screen.queryByRole("textbox", { name: "Address Whisparr can reach Cove at" })).toBeNull();
  expect(screen.queryByText(BY_HAND)).toBeNull();
  expect(connectionRows()).toEqual(["Change Whisparr address and API key"]);
});

test("Connect Whisparr to Cove lets Cove find the address, says Whisparr is trying while it runs, and then names the address Whisparr reached", async () => {
  answerSetup(WEBHOOK_MISSING);
  onRoute("GET", "callback/status", { ...CALLBACK, status: "notRegistered" });
  const answer = Promise.withResolvers<CallbackView>();
  onRoute("POST", "callback/register", () => answer.promise);
  render(withQueryClient(<WhisparrSyncPage />));
  const user = userEvent.setup();

  await user.click(await screen.findByRole("button", { name: "Connect Whisparr to Cove" }));

  const running = screen.getByRole("button", { name: /^Connecting/ });
  expect(running.getAttribute("aria-disabled")).toBe("true");
  expect(
    screen.getByText("Whisparr is trying the addresses of the computer Cove runs on."),
  ).toBeDefined();
  expect(document.querySelectorAll("svg.animate-spin")).toHaveLength(1);
  expect(callsTo("POST", "callback/register").map((call) => call.body)).toEqual([
    { callbackAddress: null },
  ]);

  answerSetup(RENAMING_ON);
  const reached: CallbackView = {
    ...CALLBACK,
    coveAddress: "http://172.18.0.5:5073",
    registeredAddress: "http://172.18.0.5:5073/api/extensions/whisparrsync/callback",
  };
  onRoute("GET", "callback/status", reached);
  answer.resolve(reached);

  const done = (
    await screen.findByText("Whisparr reaches Cove at http://172.18.0.5:5073.")
  ).closest("li");
  expect(done?.textContent).toBe(
    "DoneLet Whisparr tell Cove about downloadsWhisparr reaches Cove at http://172.18.0.5:5073.",
  );
  expect(screen.getByRole("listitem", { current: "step" }).textContent).toMatch(
    /^3FailedCheck folders and Whisparr settings/,
  );
});

test("when Whisparr reached no address, each is listed with what stopped it, and an address typed in is tried alone", async () => {
  answerSetup(WEBHOOK_MISSING);
  onRoute("GET", "callback/status", { ...CALLBACK, status: "notRegistered" });
  onRoute("POST", "callback/register", {
    ...CALLBACK,
    status: "notRegistered",
    unreached: [
      { address: "http://localhost:5073", reason: "the connection was refused" },
      { address: "http://172.18.0.5:5073", reason: "no answer" },
    ],
  });
  render(withQueryClient(<WhisparrSyncPage />));
  const user = userEvent.setup();

  await user.click(await screen.findByRole("button", { name: "Connect Whisparr to Cove" }));

  const alert = await screen.findByRole("alert");
  expect(
    within(alert).getByText("Whisparr could not reach Cove at these addresses:"),
  ).toBeDefined();
  expect(
    within(alert)
      .getAllByRole("listitem")
      .map((item) => item.textContent),
  ).toEqual([
    "http://localhost:5073 - the connection was refused",
    "http://172.18.0.5:5073 - no answer",
  ]);
  const field = screen.getByRole<HTMLInputElement>("textbox", {
    name: "Address Whisparr can reach Cove at",
  });
  expect(field.placeholder).toBe("http://192.168.1.10:5073");
  expect(
    screen.getByText(
      "Whisparr calls this address when a download finishes. Use the address of the computer Cove runs on, with Cove's port.",
    ),
  ).toBeDefined();
  expect(screen.getByRole("button", { name: BY_HAND, expanded: false })).toBeDefined();

  onRoute("POST", "callback/register", neverAnswers);
  await user.type(field, "http://192.168.1.10:5073");
  await user.click(screen.getByRole("button", { name: "Try this address" }));

  expect(callsTo("POST", "callback/register").map((call) => call.body)).toEqual([
    { callbackAddress: null },
    { callbackAddress: "http://192.168.1.10:5073" },
  ]);
  // The addresses already tried stay listed while the next one is.
  expect(within(screen.getByRole("alert")).getAllByRole("listitem")).toHaveLength(2);
});

test("an address that Whisparr reached and did not take stays in its field", async () => {
  answerSetup(WEBHOOK_MISSING);
  onRoute("GET", "callback/status", { ...CALLBACK, status: "notRegistered" });
  onRoute("POST", "callback/register", {
    ...CALLBACK,
    status: "notRegistered",
    unreached: [{ address: "http://localhost:5073", reason: "the connection was refused" }],
  });
  render(withQueryClient(<WhisparrSyncPage />));
  const user = userEvent.setup();
  await user.click(await screen.findByRole("button", { name: "Connect Whisparr to Cove" }));
  const name = "Address Whisparr can reach Cove at";
  await user.type(await screen.findByRole("textbox", { name }), "http://192.168.1.10:5073");

  onRoute("POST", "callback/register", {
    ...CALLBACK,
    status: "notRegistered",
    refusal: { kind: "refused", whisparrSaid: "database is locked", keepsEarlierWebhook: false },
  });
  await user.click(screen.getByRole("button", { name: "Try this address" }));

  await screen.findByText("Whisparr refused the webhook. Whisparr said: database is locked");
  expect(screen.getByRole<HTMLInputElement>("textbox", { name }).value).toBe(
    "http://192.168.1.10:5073",
  );
});

test("a refused change to a setting is not said of the Whisparr a new address leads to", async () => {
  answerSetup(RENAMING_ON);
  onRoute("POST", "setup/setting", { outcome: "refused" });
  onRoute(
    "PUT",
    "settings",
    savedAs({
      ...STORED_SETTINGS,
      connection: { ...STORED_SETTINGS.connection, address: "http://moved:6969" },
    }),
  );
  render(withQueryClient(<WhisparrSyncPage />));
  const user = userEvent.setup();
  await user.click(await screen.findByRole("button", { name: "Turn it off" }));
  await screen.findByText(/^Whisparr refused the change/);

  await user.click(screen.getByRole("button", { name: "Change Whisparr address and API key" }));
  await retypeAddress(user);
  await user.type(screen.getByLabelText("API key"), "the-key");
  await user.click(screen.getByRole("button", { name: "Save changes" }));

  await screen.findByText("Settings saved.");
  await waitFor(() => expect(screen.queryByText(/^Whisparr refused the change/)).toBeNull());
  expect(await screen.findByRole("button", { name: "Turn it off" })).toBeDefined();
});

test("the webhook added by hand is behind its disclosure, with the URL, the header and the page in Whisparr", async () => {
  answerSetup(WEBHOOK_MISSING);
  onRoute("GET", "callback/status", { ...CALLBACK, status: "notRegistered" });
  onRoute("POST", "callback/register", {
    ...CALLBACK,
    status: "notRegistered",
    unreached: [{ address: "http://localhost:5073", reason: "the connection was refused" }],
  });
  render(withQueryClient(<WhisparrSyncPage />));
  const user = userEvent.setup();
  await user.click(await screen.findByRole("button", { name: "Connect Whisparr to Cove" }));

  await user.click(await screen.findByText(BY_HAND));

  expect(screen.getByLabelText<HTMLInputElement>("Webhook URL").value).toBe(
    CALLBACK.registeredAddress,
  );
  expect(screen.getByRole("button", { name: "Copy URL" })).toBeDefined();
  expect(screen.getByText("X-Cove-Whisparr-Sync-Secret")).toBeDefined();
  expect(screen.getByRole("button", { name: "Copy header value" })).toBeDefined();
  expect(
    screen.getByRole<HTMLAnchorElement>("link", { name: /Whisparr's Settings → Connect/ }).href,
  ).toBe("http://whisparr:6969/settings/connect");
});

test("a registration that Whisparr refused says why, offers the steps by hand and can be pressed again, also after the setup and the webhook status are read again", async () => {
  answerSetup(WEBHOOK_MISSING);
  onRoute("GET", "callback/status", { ...CALLBACK, status: "notRegistered" });
  onRoute("POST", "callback/register", {
    ...CALLBACK,
    status: "notRegistered",
    refusal: { kind: "nameInUse", whisparrSaid: null, keepsEarlierWebhook: false },
  });
  render(withQueryClient(<WhisparrSyncPage />));
  const user = userEvent.setup();
  const connect = await screen.findByRole("button", { name: "Connect Whisparr to Cove" });
  answerSetup({ ...WEBHOOK_MISSING, checkedAtUtc: "2026-12-01T09:05:00Z" });

  await user.click(connect);

  const said = await screen.findByText(/^Whisparr already has a connection named/);
  expect(within(said).getByRole<HTMLAnchorElement>("link").href).toBe(
    "http://whisparr:6969/settings/connect",
  );
  expect(screen.getByRole("button", { name: BY_HAND, expanded: false })).toBeDefined();
  expect(screen.queryByRole("textbox", { name: "Address Whisparr can reach Cove at" })).toBeNull();

  onRoute("POST", "callback/register", {
    ...CALLBACK,
    status: "notCheckedYet",
    refusal: { kind: "notSent", whisparrSaid: null, keepsEarlierWebhook: false },
  });
  await user.click(screen.getByRole("button", { name: "Connect Whisparr to Cove" }));
  await screen.findByText("Cove could not register the webhook. Try again.");

  expect(callsTo("POST", "callback/register").map((call) => call.body)).toEqual([
    { callbackAddress: null },
    { callbackAddress: null },
  ]);
  expect(screen.getByRole("button", { name: BY_HAND })).toBeDefined();
});

test("a registration that sent nothing can be pressed again, without the steps by hand", async () => {
  answerSetup(WEBHOOK_MISSING);
  onRoute("GET", "callback/status", { ...CALLBACK, status: "notRegistered" });
  onRoute("POST", "callback/register", {
    ...CALLBACK,
    status: "notCheckedYet",
    refusal: { kind: "notSent", whisparrSaid: null, keepsEarlierWebhook: false },
  });
  render(withQueryClient(<WhisparrSyncPage />));

  await userEvent.click(await screen.findByRole("button", { name: "Connect Whisparr to Cove" }));

  expect(await screen.findByText("Cove could not register the webhook. Try again.")).toBeDefined();
  expect(
    screen.getByRole("button", { name: "Connect Whisparr to Cove" }).getAttribute("aria-disabled"),
  ).not.toBe("true");
  expect(screen.queryByRole("button", { name: BY_HAND })).toBeNull();
});

test("the Import webhook row tries the address typed into it, and keeps the address Whisparr holds when Whisparr could not reach it", async () => {
  onRoute("POST", "callback/register", {
    ...CALLBACK,
    unreached: [
      {
        address: "http://no-such-host:5073",
        reason: "Name or service not known (no-such-host:5073)",
      },
    ],
  });
  const user = await openPage();
  await user.click(screen.getByRole("button", { name: "Change Import webhook" }));
  const field = screen.getByRole<HTMLInputElement>("textbox", {
    name: "Address Whisparr can reach Cove at",
  });
  expect(field.value).toBe("http://cove:5073");
  await user.clear(field);
  await user.type(field, "http://no-such-host:5073");

  await user.click(screen.getByRole("button", { name: "Try this address" }));

  expect(within(await screen.findByRole("alert")).getByRole("listitem").textContent).toBe(
    "http://no-such-host:5073 - Name or service not known (no-such-host:5073)",
  );
  expect(callsTo("POST", "callback/register").map((call) => call.body)).toEqual([
    { callbackAddress: "http://no-such-host:5073" },
  ]);
  expect(field.value).toBe("http://no-such-host:5073");
  expect(screen.getByText("http://cove:5073")).toBeDefined();

  // An address that is not registered is on no other part of the page, so the row says it is dropped.
  await user.click(screen.getByRole("button", { name: "Cancel Import webhook" }));
  await user.click(screen.getByRole("button", { name: "Change Import webhook" }));
  expect(
    screen.getByRole<HTMLInputElement>("textbox", { name: "Address Whisparr can reach Cove at" })
      .value,
  ).toBe("http://cove:5073");
  expect(screen.queryByRole("alert")).toBeNull();
});

test("an edited webhook URL stays while its part and its row are closed, until a registration at a new address", async () => {
  const user = await openPage();
  const url = () => screen.getByLabelText<HTMLInputElement>("Webhook URL");
  const openRow = () => user.click(screen.getByRole("button", { name: "Change Import webhook" }));
  const pressByHand = () => user.click(screen.getByRole("button", { name: BY_HAND }));
  await openRow();
  await pressByHand();
  const typed = "http://proxy/callback";
  await user.clear(url());
  expect(url().value).toBe("");
  await user.type(url(), typed);

  await pressByHand();
  await pressByHand();
  expect(url().value).toBe(typed);

  await user.click(screen.getByRole("button", { name: "Close Import webhook" }));
  await openRow();
  await pressByHand();
  expect(url().value).toBe(typed);

  onRoute("POST", "callback/register", CALLBACK);
  await user.click(screen.getByRole("button", { name: "Try this address" }));
  await screen.findByText("Whisparr reaches Cove at http://cove:5073.");
  expect(url().value).toBe(typed);

  const moved = "http://moved:5073/callback";
  onRoute("POST", "callback/register", { ...CALLBACK, registeredAddress: moved });
  await user.click(screen.getByRole("button", { name: "Try this address" }));
  await waitFor(() => expect(url().value).toBe(moved));
});

test("the Import webhook row says that Whisparr reaches Cove once the address works, until another is typed", async () => {
  const reached = "Whisparr reaches Cove at http://cove:5073.";
  onRoute("POST", "callback/register", CALLBACK);
  const user = await openPage();
  await user.click(screen.getByRole("button", { name: "Change Import webhook" }));
  expect(screen.queryByText(reached)).toBeNull();

  await user.click(screen.getByRole("button", { name: "Try this address" }));
  expect(await screen.findByText(reached)).toBeDefined();

  await user.type(screen.getByLabelText("Address Whisparr can reach Cove at"), "1");
  expect(screen.queryByText(reached)).toBeNull();
});

test("a row that comes back holding an edit opens without taking the focus, and stays open when the edit is undone", async () => {
  const user = await openPage();
  await user.click(screen.getByRole("button", { name: "Change Import webhook" }));
  const name = "Address Whisparr can reach Cove at";
  await user.type(screen.getByRole("textbox", { name }), "0");
  answerCheckAgain(setupFailing({ kind: "connection", reason: "unreachable" }));
  await user.click(screen.getByRole("button", { name: "Check again" }));
  await screen.findByRole("heading", { name: "Whisparr Sync has stopped" });
  answerSetup();
  onRoute("POST", "connection/test", CONNECTED);
  await user.click(screen.getByRole("button", { name: "Test connection" }));

  const field = await screen.findByRole<HTMLInputElement>("textbox", { name });
  expect(field.value).toBe("http://cove:50730");
  expect(document.activeElement).not.toBe(field);

  await user.type(field, "{Backspace}");

  expect(document.activeElement).toBe(field);
  expect(screen.getByRole("button", { name: "Close Import webhook" })).toBeDefined();
});

test("Whisparr's own messages in the status card link to its status page", async () => {
  onRoute(
    "GET",
    "whisparr-health",
    healthWarning("No root folder.", "https://wiki.servarr.com/whisparr/system"),
  );
  const user = await openPage();

  const messages = within(screen.getByRole("region", { name: "Status" }));
  await user.click(await messages.findByRole("button", { name: "Whisparr reports 1 message" }));
  expect(
    messages.getByRole<HTMLAnchorElement>("link", { name: /Whisparr's System → Status/ }).href,
  ).toBe("http://whisparr:6969/system/status");
});

const TWO_PROFILES = qualityProfiles({
  qualityProfiles: [
    { id: 1, name: "Any", cutoffName: null },
    { id: 4, name: "HD-1080p", cutoffName: "WEBDL-1080p" },
  ],
});

const profile = () => screen.getByRole<HTMLSelectElement>("combobox", { name: "Quality profile" });
test("a chosen profile is saved with the Whisparr it was chosen from", async () => {
  onRoute("GET", "adding/quality-profiles", TWO_PROFILES);
  const chosen = { id: 4, name: "HD-1080p" };
  onRoute("PUT", "settings", savedAs({ ...STORED_SETTINGS, qualityProfile: chosen }));
  render(withQueryClient(<WhisparrSyncPage />));
  const user = userEvent.setup();
  await screen.findByRole("option", { name: "HD-1080p" });

  await user.selectOptions(profile(), "HD-1080p");
  expect(screen.getByText("The quality profile is not saved yet.")).toBeDefined();
  await user.click(screen.getByRole("button", { name: "Save changes" }));

  expect(await screen.findByText("Settings saved.")).toBeDefined();
  expect(callsTo("PUT", "settings").map((call) => call.body)).toEqual([
    {
      ...NOTHING_WRITTEN,
      qualityProfile: chosen,
      qualityProfileAddress: "http://whisparr:6969",
    },
  ]);
  expect(profile().value).toBe("4");
});

test("a profile the server did not take leaves the form, and the page reads the new Whisparr", async () => {
  onRoute("GET", "adding/quality-profiles", TWO_PROFILES);
  const moved = { ...STORED_SETTINGS.connection, address: "http://moved:6969" };
  onRoute("PUT", "settings", {
    settings: { ...STORED_SETTINGS, connection: moved },
    qualityProfileRefused: true,
  });
  render(withQueryClient(<WhisparrSyncPage />));
  const user = userEvent.setup();
  await screen.findByRole("option", { name: "HD-1080p" });
  await user.selectOptions(profile(), "HD-1080p");
  const webhookReads = callsTo("GET", "callback/status").length;
  onRoute(
    "GET",
    "adding/quality-profiles",
    qualityProfiles({
      address: moved.address,
      qualityProfiles: [{ id: 1, name: "Everything", cutoffName: null }],
    }),
  );
  await user.click(screen.getByRole("button", { name: "Save changes" }));

  expect(
    await screen.findByText(
      "The quality profile was not saved, because the Whisparr address changed. Choose it again.",
    ),
  ).toBeDefined();
  expect(await screen.findByRole("option", { name: "Everything (default)" })).toBeDefined();
  expect(profile().value).toBe("");
  expect(callsTo("GET", "callback/status").length).toBeGreaterThan(webhookReads);
});

test("a save of a new address takes the profiles of the Whisparr before it off the page at once", async () => {
  onRoute("GET", "adding/quality-profiles", TWO_PROFILES);
  onRoute("PUT", "settings", savedAs(STORED_SETTINGS));
  const user = await openPage();
  await screen.findByRole("option", { name: "HD-1080p" });
  await retypeAddress(user);
  await user.type(screen.getByLabelText("API key"), "the-key");

  onRoute("GET", "adding/quality-profiles", neverAnswers);
  await user.click(screen.getByRole("button", { name: "Save changes" }));

  expect(await screen.findByText("Settings saved.")).toBeDefined();
  expect(screen.queryByRole("option", { name: "HD-1080p" })).toBeNull();
});

test("Check again reads the webhook status, the library paths and the profiles again, and a background setup reading only when a check changes", async () => {
  const unreachable = setupFailing({ kind: "connection", reason: "unreachable" });
  const client = createTestQueryClient();
  render(withQueryClient(<WhisparrSyncPage />, client));
  await screen.findByRole("heading", { name: `Connected to Whisparr ${WHISPARR_VERSION}` });
  const reads = () =>
    ["callback/status", "addressing/folder-mappings", "adding/quality-profiles"].map(
      (route) => callsTo("GET", route).length,
    );
  const takeReading = async (view: typeof unreachable) => {
    answerSetup(view);
    await act(() => client.invalidateQueries({ queryKey: whisparrSyncGetSetupCheckQueryKey() }));
    // The page has drawn the reading, and what it asks for has been sent.
    await act(() => new Promise((resolve) => setTimeout(resolve, 20)));
  };
  answerCheckAgain({ ...SETUP_READY, checkedAtUtc: "2026-12-01T10:00:00Z" });
  const before = reads();
  const messagesBefore = callsTo("GET", "whisparr-health").length;
  await userEvent.click(screen.getByRole("button", { name: "Check again" }));
  await waitFor(() => {
    expect(reads()).toEqual(before.map((count) => count + 1));
    expect(callsTo("GET", "whisparr-health")).toHaveLength(messagesBefore + 1);
  });
  const answering = reads();

  await takeReading({ ...SETUP_READY, checkedAtUtc: "2026-12-01T10:01:00Z" });
  expect(reads()).toEqual(answering);

  await takeReading({ ...unreachable, checkedAtUtc: "2026-12-01T10:02:00Z" });
  const stopped = reads();
  expect(stopped).toEqual(answering.map((count) => count + 1));

  await takeReading({ ...unreachable, checkedAtUtc: "2026-12-01T10:03:00Z" });
  expect(reads()).toEqual(stopped);

  await takeReading({ ...SETUP_READY, checkedAtUtc: "2026-12-01T10:04:00Z" });
  expect(reads()).toEqual(stopped.map((count) => count + 1));
});

// A setup reading stores the webhook status and the library paths it found, and the page reads them.
test("a webhook added in Whisparr itself is not called missing once a background setup reading finds it", async () => {
  const missing = "Whisparr does not have Cove's import webhook.";
  answerSetup(WEBHOOK_MISSING);
  onRoute("GET", "callback/status", { ...CALLBACK, status: "notRegistered" });
  const client = createTestQueryClient();
  render(withQueryClient(<WhisparrSyncPage />, client));
  await screen.findByRole("button", { name: "Connect Whisparr to Cove" });

  answerSetup();
  onRoute("GET", "callback/status", CALLBACK);
  await act(() => client.invalidateQueries({ queryKey: whisparrSyncGetSetupCheckQueryKey() }));

  await screen.findByRole("heading", { name: `Connected to Whisparr ${WHISPARR_VERSION}` });
  await waitFor(() => expect(screen.queryByText(missing)).toBeNull());
});

test("a save of a new address reads the webhook status once until the setup answers for it", async () => {
  const user = await openPage();
  await retypeAddress(user);
  await user.type(screen.getByLabelText("API key"), "the-key");
  const before = callsTo("GET", "callback/status").length;

  onRoute("GET", "setup", neverAnswers);
  await user.click(screen.getByRole("button", { name: "Save changes" }));

  expect(await screen.findByText("Settings saved.")).toBeDefined();
  await act(() => new Promise((resolve) => setTimeout(resolve, 20)));
  expect(callsTo("GET", "callback/status")).toHaveLength(before + 1);
});

test("while the Whisparr address is changed the profile cannot be chosen", async () => {
  onRoute("GET", "adding/quality-profiles", TWO_PROFILES);
  const user = await openPage();
  await screen.findByRole("option", { name: "HD-1080p" });
  await user.selectOptions(profile(), "HD-1080p");

  await retypeAddress(user);

  expect(profile().disabled).toBe(true);
  expect(profile().value).toBe("");
  expect(screen.getByText("Save the new Whisparr address first.")).toBeDefined();
});

const NEEDS_A_PATH: FolderAgreementView["roots"][number] = {
  root: "/other",
  state: "needsPath",
  instancePath: null,
  mapping: null,
  refusal: "nothingResolved",
  pathsTried: [],
};

const PATH_ASKED_FOR = setupFailing({
  kind: "rootFolders",
  subject: "/mnt/other",
  reason: "rootNotInCoveLibrary",
  agreement: "nothingResolved",
});

const pathsRow = () => screen.queryByRole("button", { name: /Library paths$/ });

test("a folder whose path a root folder check asks for is listed with that check, and only marked in the connection card", async () => {
  answerSetup(PATH_ASKED_FOR);
  onRoute("GET", "addressing/folder-mappings", { roots: [NEEDS_A_PATH, ...SETTLED_FOLDER.roots] });
  render(withQueryClient(<WhisparrSyncPage />));
  const user = userEvent.setup();

  const asked = await screen.findByRole("region", {
    name: "Library paths that need a path in Whisparr",
  });
  expect(asked.textContent).toContain("/other");
  expect(asked.textContent).not.toContain("/media");
  expect(connectionRows()).toEqual(EVERY_ROW);

  const card = within(screen.getByRole("region", { name: "Connection" }));
  expect(card.getByText("1 needs a path")).toBeDefined();
  await user.click(card.getByRole("button", { name: "Show Library paths" }));
  expect(card.getByText("Needs a path")).toBeDefined();
  expect(card.queryByRole("textbox")).toBeNull();
  expect(screen.getAllByRole("textbox", { name: "Path in Whisparr: /other" })).toHaveLength(1);
});

test("a root folder added in Whisparr itself has its path asked for once a background setup reading finds it", async () => {
  const client = createTestQueryClient();
  render(withQueryClient(<WhisparrSyncPage />, client));
  await screen.findByRole("heading", { name: `Connected to Whisparr ${WHISPARR_VERSION}` });

  answerSetup(PATH_ASKED_FOR);
  onRoute("GET", "addressing/folder-mappings", { roots: [NEEDS_A_PATH] });
  await act(() => client.invalidateQueries({ queryKey: whisparrSyncGetSetupCheckQueryKey() }));

  expect(await screen.findByRole("textbox", { name: "Path in Whisparr: /other" })).toBeDefined();
});

test("a path saved in the setup card moves the folder to the connection card, which opens on the answer", async () => {
  answerSetup(PATH_ASKED_FOR);
  onRoute("GET", "addressing/folder-mappings", { roots: [NEEDS_A_PATH] });
  onRoute("PUT", "addressing/folder-mappings", { outcome: "stored", refusal: null });
  render(withQueryClient(<WhisparrSyncPage />));
  const user = userEvent.setup();
  await user.type(
    await screen.findByRole("textbox", { name: "Path in Whisparr: /other" }),
    "/data/other",
  );
  expect(pathsRow()?.textContent).toBe("Show");

  onRoute("GET", "addressing/folder-mappings", {
    roots: [
      {
        ...NEEDS_A_PATH,
        state: "found",
        refusal: null,
        instancePath: "/data/other",
        mapping: "/data/other",
      },
    ],
  });
  await user.click(screen.getByRole("button", { name: "Save /other" }));

  const card = within(await screen.findByRole("region", { name: "Connection" }));
  expect(
    await card.findByText(
      "Path saved. To use it for scenes already in Whisparr, run Library sync below.",
    ),
  ).toBeDefined();
  expect(card.getByText("/data/other")).toBeDefined();
});

test("a folder that needs something opens the library paths, and Hide keeps them closed and what is typed", async () => {
  onRoute("GET", "addressing/folder-mappings", {
    roots: [
      NEEDS_A_PATH,
      { ...NEEDS_A_PATH, root: "/new", state: "needsScannedVideo", refusal: "noFileToProbeWith" },
    ],
  });
  render(withQueryClient(<WhisparrSyncPage />));
  const user = userEvent.setup();

  await user.type(
    await screen.findByRole("textbox", { name: "Path in Whisparr: /other" }),
    "/typed",
  );
  await user.click(screen.getByRole("button", { name: "Hide Library paths" }));
  expect(screen.queryByRole("textbox", { name: "Path in Whisparr: /other" })).toBeNull();
  expect(screen.getByText("1 needs a path")).toBeDefined();
  expect(screen.getByText("1 needs a scanned video")).toBeDefined();

  await user.click(screen.getByRole("button", { name: "Show Library paths" }));
  expect(
    screen.getByRole<HTMLInputElement>("textbox", { name: "Path in Whisparr: /other" }).value,
  ).toBe("/typed");
});

test("library paths that need nothing stay closed until they are asked for", async () => {
  onRoute("GET", "addressing/folder-mappings", SETTLED_FOLDER);
  render(withQueryClient(<WhisparrSyncPage />));
  const user = userEvent.setup();

  expect(await screen.findByText("Found in Whisparr")).toBeDefined();
  expect(screen.queryByText("/data/media")).toBeNull();

  await user.click(screen.getByRole("button", { name: "Show Library paths", expanded: false }));
  expect(screen.getByText("/data/media")).toBeDefined();
});

test("Cove with no library path says where to add one and has nothing to show", async () => {
  render(withQueryClient(<WhisparrSyncPage />));

  expect(await screen.findByText(/^Cove has no library path\. Add one in/)).toBeDefined();
  expect(pathsRow()).toBeNull();
});

test("library paths that could not be read can be read again from their row", async () => {
  onRoute("GET", "addressing/folder-mappings", errorAnswer(500));
  render(withQueryClient(<WhisparrSyncPage />));
  const user = userEvent.setup();

  expect(
    (await screen.findByText("Cove could not read the library paths.")).closest("[role=alert]"),
  ).not.toBeNull();
  onRoute("GET", "addressing/folder-mappings", SETTLED_FOLDER);
  await user.click(screen.getByRole("button", { name: "Try again: Library paths" }));

  const summary = await screen.findByText("Found in Whisparr");
  // The pressed control went away with the failure.
  expect(document.activeElement).not.toBe(document.body);
  expect(document.activeElement?.contains(summary)).toBe(true);
});

test("library paths that cannot be read again stay, and say that they are the last ones read", async () => {
  onRoute("GET", "addressing/folder-mappings", SETTLED_FOLDER);
  const client = createTestQueryClient();
  render(withQueryClient(<WhisparrSyncPage />, client));
  await screen.findByText("Found in Whisparr");

  onRoute("GET", "addressing/folder-mappings", errorAnswer(500));
  await act(() => client.invalidateQueries({ queryKey: whisparrSyncGetFolderMappingsQueryKey() }));

  expect(
    await screen.findByText("Cove could not read this again. These are the last values it read."),
  ).toBeDefined();
  expect(screen.getByText("Found in Whisparr")).toBeDefined();
});

test("removing the set path of the only listed folder, no longer a library path, says so in its place", async () => {
  onRoute("GET", "addressing/folder-mappings", {
    roots: [
      { ...NEEDS_A_PATH, state: "noLongerALibraryPath", refusal: null, mapping: "/data/other" },
    ],
  });
  onRoute("PUT", "addressing/folder-mappings", { outcome: "removed", refusal: null });
  render(withQueryClient(<WhisparrSyncPage />));
  const user = userEvent.setup();
  await user.click(await screen.findByRole("button", { name: "Show Library paths" }));

  onRoute("GET", "addressing/folder-mappings", { roots: [] });
  await user.click(screen.getByRole("button", { name: "Remove this path /other" }));
  await waitFor(() => expect(screen.queryByText("/other")).toBeNull());

  const answer = screen.getByText("Path removed.");
  expect(document.activeElement).not.toBe(document.body);
  expect(document.activeElement?.contains(answer)).toBe(true);
});

test("a sentence names Check again only while the page has that control", async () => {
  onRoute("GET", "addressing/folder-mappings", {
    roots: [{ ...NEEDS_A_PATH, state: "notRead", refusal: "probeCouldNotBeRead" }],
  });
  render(withQueryClient(<WhisparrSyncPage />));
  expect(
    await screen.findByText("Cove could not read this path. Select Check again above."),
  ).toBeDefined();

  cleanup();
  answerSetup(setupFailing({ kind: "callback", reason: "notRegistered" }));
  render(withQueryClient(<WhisparrSyncPage />));
  expect(await screen.findByText("Cove could not read this path.")).toBeDefined();
});

test("the status card counts the videos with a link in question under the last import", async () => {
  onRoute("GET", "callback/status", { ...CALLBACK, lastImportAtUtc: new Date().toISOString() });
  onRoute("POST", "/api/videos/match-results/bins", [
    { outcome: "LinkQuestioned", fromPercent: 95, count: 2 },
  ]);
  render(withQueryClient(<WhisparrSyncPage />));
  const link = await screen.findByRole("link", { name: "2 videos" });

  const line = link.closest("p");
  expect(line?.textContent).toBe("Link in question: 2 videos.");
  expect(line?.previousElementSibling?.textContent).toMatch(/^Last import: /);
  await userEvent.setup().click(link);

  expect(window.location.href).toContain(QUESTIONED_LINKS_HREF);
});

test("Review opens the page of what waits, and Back returns to the settings", async () => {
  onRoute("GET", "waiting/count", { downloads: 1, files: 0, hasUnlistedFiles: false });
  onRoute("GET", "import/banner", bannerOf());
  onRoute("GET", "downloads/stuck", {
    count: 1,
    downloads: [stuckDownload()],
    mayDeleteFiles: true,
  });
  goTo("/settings/whisparr-sync");
  render(withQueryClient(<WhisparrSyncPage />));
  const user = userEvent.setup();

  await user.click(await screen.findByRole("button", { name: "Review" }));
  expect(window.location.href).toContain(WAITING_HREF);
  const page = await screen.findByRole("region", { name: "Waiting for you" });
  expect(screen.queryByRole("region", { name: "Connection" })).toBeNull();
  expect(document.activeElement).toBe(
    within(page).getByRole("heading", { level: 3 }).parentElement,
  );

  await user.click(screen.getByRole("button", { name: "Back to Whisparr Sync" }));
  const connection = await screen.findByRole("region", { name: "Connection" });
  expect(document.activeElement?.contains(connection)).toBe(true);
  expect(document.activeElement).not.toBe(document.body);
  goTo("/");
});

test.each([
  ["nothing waits", { downloads: 0, files: 0, hasUnlistedFiles: false }],
  ["only the downloads could not be read", { downloads: null, files: 0, hasUnlistedFiles: false }],
])("the page shows no bar when %s", async (_, waiting) => {
  onRoute("GET", "waiting/count", waiting);
  render(withQueryClient(<WhisparrSyncPage />));
  await screen.findByRole("heading", { name: `Connected to Whisparr ${WHISPARR_VERSION}` });
  await waitFor(() => {
    expect(callsTo("GET", "waiting/count")).toHaveLength(1);
  });

  expect(screen.queryByText(/waiting for you/)).toBeNull();
});
