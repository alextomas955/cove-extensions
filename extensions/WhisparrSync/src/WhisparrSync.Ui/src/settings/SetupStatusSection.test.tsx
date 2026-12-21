// @vitest-environment jsdom
import type { ReactNode } from "react";
import { afterEach, beforeEach, expect, test, vi } from "vitest";
import { cleanup, render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { callsTo, jsonResponse, onRoute, resetHost } from "../common/lib/testHost";
import { withQueryClient } from "../common/lib/testQueryClient";
import { SETUP_READY } from "../common/lib/testSetup";
import type {
  CallbackView,
  SetupCheckItem,
  SetupCheckKind,
  SetupCheckView,
  WhisparrHealthView,
  WhisparrSyncSettingsView,
} from "../wire";

vi.mock("@cove/runtime/api", () => import("../common/lib/testHost"));

const { SetupStatusSection } = await import("./SetupStatusSection");
const { useSetupCheck } = await import("./useSetupCheck");

const SETTINGS: WhisparrSyncSettingsView = {
  upgradeBehavior: "add",
  webAddress: "http://localhost:6969/",
  linkAfterScan: false,
  connection: {
    address: "http://whisparr:6969",
    keyIsSet: true,
    recordedVersion: "3.4.0.1500",
    lastReachableAtUtc: "2026-12-01T08:50:00Z",
  },
};

const REGISTERED: CallbackView = {
  status: "registered",
  secretHeader: "X-Cove-Whisparr-Sync-Secret",
  secret: "secret",
  registeredAddress: "http://cove:5073/api/extensions/whisparrsync/callback",
  lastEventSecretPosition: "outOfBand",
  lastImportAtUtc: "2026-12-01T08:58:00Z",
  refusal: null,
  registrationIsSafe: true,
  coveAddress: "http://cove:5073",
  unreached: [],
};

function Status({
  webhookForm = null,
  registration = { view: REGISTERED, readFailed: false },
}: Readonly<{
  webhookForm?: ReactNode;
  registration?: { view: CallbackView | null; readFailed: boolean };
}>) {
  return (
    <SetupStatusSection
      setup={useSetupCheck()}
      settings={SETTINGS}
      now={Date.parse("2026-12-01T09:00:00Z")}
      registration={registration}
      connectionControls={<button type="button">Test connection</button>}
      testAnswered={false}
      webhookForm={webhookForm}
      folderPrompts={null}
    />
  );
}

beforeEach(() => {
  resetHost();
  onRoute("GET", "whisparr-health", { outcome: "read", messages: [] } satisfies WhisparrHealthView);
});

afterEach(cleanup);

function reading(...items: SetupCheckItem[]): SetupCheckView {
  return { ready: false, checkedAtUtc: "2026-12-01T09:00:00Z", items };
}

function check(
  kind: SetupCheckKind,
  state: SetupCheckItem["state"],
  reason: SetupCheckItem["reason"] = null,
  subject: string | null = null,
): SetupCheckItem {
  return { kind, state, subject, reason, agreement: null };
}

const UNREACHABLE = reading(
  check("connection", "failed", "unreachable"),
  check("metadataSource", "notRun"),
  check("callback", "notRun"),
);

const RENAMING_ON = reading(
  check("connection", "passed"),
  check("callback", "passed"),
  check("renaming", "failed", "renamingOn"),
);

// The numbered steps, each read as one line of text.
async function steps(): Promise<(string | null)[]> {
  const [list] = await screen.findAllByRole("list");
  return within(list)
    .getAllByRole("listitem")
    .filter((item) => item.parentElement === list)
    .map((item) => item.textContent);
}

test("a setting left to change is listed in the current third step, after two done steps", async () => {
  onRoute(
    "GET",
    "setup",
    reading(
      check("connection", "passed"),
      check("metadataSource", "passed"),
      check("rootFolders", "passed", null, "/data/media"),
      {
        kind: "rootFolders",
        state: "failed",
        subject: "/mnt/other",
        reason: "rootNotInCoveLibrary",
        agreement: "nothingResolved",
      },
      check("renaming", "failed", "renamingOn"),
      check("callback", "passed"),
      check("monitorNewItems", "warning", "monitorNewItemsOff"),
    ),
  );
  render(withQueryClient(<Status />));

  expect(await screen.findByRole("heading", { name: "Set up Whisparr Sync" })).toBeTruthy();
  expect(await steps()).toEqual([
    "DoneConnect to WhisparrWhisparr 3.4.0.1500 at http://whisparr:6969.",
    "DoneLet Whisparr tell Cove about downloadsWhisparr reaches Cove at http://cove:5073.",
    "FailedCheck folders and Whisparr settings" +
      "FailedRoot folder/mnt/other" +
      'Enter the path Whisparr uses for this folder under "Folder paths in Whisparr" below.' +
      "FailedFile renaming" +
      'Turn off "Rename Scenes" and "Rename Movies" in Whisparr\'s Settings → Media Management (opens in a new tab).' +
      "WarningMonitor New Items" +
      'Turn on "Monitor New Items" in Whisparr\'s Settings → General (opens in a new tab) so that Whisparr downloads new scenes.' +
      "Check again",
  ]);
  expect(screen.getByRole("listitem", { current: "step" }).textContent).toMatch(
    /^FailedCheck folders/,
  );
  expect(
    screen.getByRole<HTMLAnchorElement>("link", { name: /Settings → Media Management/ }).href,
  ).toBe("http://localhost:6969/settings/mediamanagement");
});

test("a missing webhook makes connecting Whisparr to Cove the current step, and the settings after it wait", async () => {
  onRoute(
    "GET",
    "setup",
    reading(
      check("connection", "passed"),
      check("renaming", "failed", "renamingOn"),
      check("callback", "failed", "notRegistered"),
    ),
  );
  render(
    withQueryClient(
      <Status webhookForm={<button type="button">Connect Whisparr to Cove</button>} />,
    ),
  );

  expect(await screen.findByRole("heading", { name: "Set up Whisparr Sync" })).toBeTruthy();
  expect(await steps()).toEqual([
    "DoneConnect to WhisparrWhisparr 3.4.0.1500 at http://whisparr:6969.",
    "2Let Whisparr tell Cove about downloadsConnect Whisparr to Cove",
    "3Check folders and Whisparr settings",
  ]);
});

test.each([
  {
    agreement: "noFileToProbeWith" as const,
    sentence:
      "Add one video to the library path that holds this root folder. Then scan the library.",
  },
  {
    agreement: null,
    sentence:
      "Add this folder in Settings → Library → Paths & Storage, or remove it from Whisparr's root folders.",
  },
])(
  "a root folder no library path holds, with agreement $agreement, says what to do",
  async ({ agreement, sentence }) => {
    onRoute(
      "GET",
      "setup",
      reading(check("connection", "passed"), check("callback", "passed"), {
        kind: "rootFolders",
        state: "failed",
        subject: "/data/media",
        reason: "rootNotInCoveLibrary",
        agreement,
      }),
    );
    render(withQueryClient(<Status />));

    expect((await steps())[2]).toBe(
      `FailedCheck folders and Whisparr settingsFailedRoot folder/data/media${sentence}Check again`,
    );
  },
);

test("a ready setup shows no steps and lists each warning with what to change", async () => {
  onRoute("GET", "setup", {
    ready: true,
    checkedAtUtc: "2026-12-01T09:00:00Z",
    items: [
      check("connection", "passed"),
      check("metadataServer", "warning", "noMetadataServer"),
      check("callback", "passed"),
    ],
  } satisfies SetupCheckView);
  render(withQueryClient(<Status />));

  expect(await screen.findByRole("heading", { name: "Whisparr Sync is set up" })).toBeTruthy();
  expect(screen.queryByRole("listitem", { current: "step" })).toBeNull();
  expect(screen.getAllByRole("list")[0].textContent).toBe(
    "WarningCove metadata server" +
      "Cove holds imports until you add a metadata server in Settings → Data Sources & Data → Metadata Servers.",
  );
  expect(screen.getByRole("group").textContent).toBe(
    "2 checks passedWhisparr connectionImport webhook",
  );
});

test.each([
  {
    reason: "unreachable",
    line:
      "Cove could not reach Whisparr at http://whisparr:6969. Start Whisparr, or correct the address." +
      "Last successful connection test: 10 min ago.",
  },
  {
    reason: "keyRejected",
    line: "Whisparr refused the API key. Copy the API key from Whisparr's Settings → General (opens in a new tab).",
  },
] as const)(
  "a connection that fails as $reason makes connecting the current step, with its reason and its controls",
  async ({ reason, line }) => {
    onRoute(
      "GET",
      "setup",
      reading(
        check("connection", "failed", reason),
        check("metadataSource", "notRun"),
        check("callback", "notRun"),
      ),
    );
    render(withQueryClient(<Status />));

    expect(await screen.findByRole("heading", { name: "Set up Whisparr Sync" })).toBeTruthy();
    expect(await steps()).toEqual([
      "FailedConnect to Whisparr" + line + "Test connection",
      "2Let Whisparr tell Cove about downloads",
      "3Check folders and Whisparr settings",
    ]);
  },
);

test("a ready setup names the connected Whisparr", async () => {
  onRoute("GET", "setup", SETUP_READY);
  render(withQueryClient(<Status />));

  expect(await screen.findByText("Whisparr Sync is set up")).toBeTruthy();
  expect(await screen.findByText("Whisparr 3.4.0.1500 at http://whisparr:6969.")).toBeTruthy();
});

// The held reading is not taken again on its own, so a Whisparr that stopped since still reads as
// set up. Its age is what tells the reader how old that verdict is.
test("a ready setup says when its checks last ran", async () => {
  onRoute("GET", "setup", { ...SETUP_READY, checkedAtUtc: "2026-12-01T08:48:00Z" });
  render(withQueryClient(<Status />));

  expect(await screen.findByText("Last checked: 12 min ago.")).toBeTruthy();
});

test("Check again takes a fresh reading and shows it in place of the held one", async () => {
  const user = userEvent.setup();
  onRoute("GET", "setup", RENAMING_ON);
  onRoute("POST", "setup/check", SETUP_READY);
  render(withQueryClient(<Status />));
  await user.click(await screen.findByRole("button", { name: "Check again" }));

  expect(await screen.findByRole("heading", { name: "Whisparr Sync is set up" })).toBeTruthy();
  expect(callsTo("POST", "setup/check")).toHaveLength(1);
  // The fresh reading replaces the held one, so the list is not read a second time.
  expect(callsTo("GET", "setup")).toHaveLength(1);
  // The card also states what Whisparr's own health read answered, so that is read again.
  await waitFor(() => {
    expect(callsTo("GET", "whisparr-health")).toHaveLength(2);
  });
});

test("a Check again that failed says so and keeps the last result on screen", async () => {
  const user = userEvent.setup();
  onRoute("GET", "setup", RENAMING_ON);
  onRoute("POST", "setup/check", () => jsonResponse({ title: "Internal Server Error" }, 500));
  render(withQueryClient(<Status />));
  await user.click(await screen.findByRole("button", { name: "Check again" }));

  const failure = await screen.findByText(
    "Cove could not run the checks again. This is the last result.",
  );
  const step = screen.getByRole("listitem", { current: "step" });
  expect(step.textContent).toMatch(/^FailedCheck folders/);
  // At the top of the card, not at the foot.
  expect(failure.compareDocumentPosition(step) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
});

test("a setup read that failed says the setup could not be checked", async () => {
  onRoute("GET", "setup", () => Promise.reject(new Error("nothing answered")));
  render(withQueryClient(<Status />));

  expect(
    await screen.findByText("Cove could not check the Whisparr Sync setup. Select Check again."),
  ).toBeTruthy();
  expect(screen.queryByRole("list")).toBeNull();
});

// With no result on screen, a sentence about the last result would point at nothing.
test("a Check again that failed with no result on screen adds nothing about a last result", async () => {
  const user = userEvent.setup();
  onRoute("GET", "setup", () => Promise.reject(new Error("nothing answered")));
  onRoute("POST", "setup/check", () => jsonResponse({ title: "Internal Server Error" }, 500));
  render(withQueryClient(<Status />));
  await screen.findByText("Cove could not check the Whisparr Sync setup. Select Check again.");

  await user.click(screen.getByRole("button", { name: "Check again" }));

  // Settled once the control row is no longer busy.
  await waitFor(() => {
    expect(callsTo("POST", "setup/check")).toHaveLength(1);
    expect(document.querySelector('[aria-busy="true"]')).toBeNull();
  });
  expect(screen.queryByText(/This is the last result/)).toBeNull();
});

const WEBHOOK_MISSING = reading(
  check("connection", "passed"),
  check("callback", "failed", "notRegistered"),
);

test.each([
  { at: "the connection step", view: UNREACHABLE },
  { at: "the webhook step", view: WEBHOOK_MISSING },
])(
  "at $at, the step's own control is the only test and Check again is absent",
  async ({ view }) => {
    onRoute("GET", "setup", view);
    render(
      withQueryClient(
        <Status webhookForm={<button type="button">Connect Whisparr to Cove</button>} />,
      ),
    );

    await screen.findByRole("listitem", { current: "step" });
    expect(screen.queryByRole("button", { name: "Check again" })).toBeNull();
  },
);

test("at the checks step, Check again is in the step and not in the card's header", async () => {
  onRoute("GET", "setup", RENAMING_ON);
  render(withQueryClient(<Status />));

  const control = await screen.findByRole("button", { name: "Check again" });
  expect(screen.getAllByRole("button", { name: "Check again" })).toHaveLength(1);
  expect(control.closest("header")).toBeNull();
  expect(control.closest("li")).toBe(screen.getByRole("listitem", { current: "step" }));
});

test.each([
  { at: "a ready setup", answer: () => jsonResponse(SETUP_READY) },
  { at: "a setup read that failed", answer: () => Promise.reject(new Error("nothing answered")) },
])("at $at, Check again is in the card's header", async ({ answer }) => {
  onRoute("GET", "setup", answer);
  render(withQueryClient(<Status />));

  const control = await screen.findByRole("button", { name: "Check again" });
  expect(screen.getAllByRole("button", { name: "Check again" })).toHaveLength(1);
  expect(control.closest("header")).not.toBeNull();
});

test.each([
  {
    named: "an import that arrived",
    registration: { view: REGISTERED, readFailed: false },
    sentence: "Import webhook registered. Last import: 2 min ago.",
  },
  {
    named: "no import yet",
    registration: { view: { ...REGISTERED, lastImportAtUtc: null }, readFailed: false },
    sentence: "Import webhook registered. No import yet.",
  },
  {
    named: "a webhook never checked",
    registration: { view: { ...REGISTERED, status: "notCheckedYet" as const }, readFailed: false },
    sentence: "Cove has not checked the import webhook yet.",
  },
  {
    named: "a status that could not be read",
    registration: { view: null, readFailed: true },
    sentence: "Cove could not read the webhook status. Select Check again.",
  },
])(
  "a ready setup states the import webhook's status: $named",
  async ({ registration, sentence }) => {
    onRoute("GET", "setup", SETUP_READY);
    render(withQueryClient(<Status registration={registration} />));

    await screen.findByRole("heading", { name: "Whisparr Sync is set up" });
    expect(screen.getByText(sentence)).toBeDefined();
  },
);

test("a delivery that carried the secret in the address adds the standing note under the status", async () => {
  onRoute("GET", "setup", SETUP_READY);
  render(
    withQueryClient(
      <Status
        registration={{
          view: { ...REGISTERED, lastEventSecretPosition: "address" },
          readFailed: false,
        }}
      />,
    ),
  );

  expect((await screen.findByRole("note")).textContent).toBe(
    "The webhook secret is in the URL, where proxies can log it. To move it to a header, select Try this address in Options → Import webhook.",
  );
});

test("Whisparr's health is listed under the steps, and not while the connection step is current", async () => {
  const user = userEvent.setup();
  onRoute("GET", "whisparr-health", {
    outcome: "read",
    messages: [{ level: "error", message: "Unable to communicate with SABnzbd.", wikiUrl: null }],
  } satisfies WhisparrHealthView);
  onRoute("GET", "setup", RENAMING_ON);
  onRoute("POST", "setup/check", UNREACHABLE);
  render(withQueryClient(<Status />));

  expect(await screen.findByText("Unable to communicate with SABnzbd.")).toBeDefined();
  expect(screen.getByRole("heading", { name: "Whisparr health" })).toBeDefined();

  await user.click(screen.getByRole("button", { name: "Check again" }));

  await screen.findByRole("heading", { name: "Set up Whisparr Sync" });
  expect(screen.queryByText("Unable to communicate with SABnzbd.")).toBeNull();
});
