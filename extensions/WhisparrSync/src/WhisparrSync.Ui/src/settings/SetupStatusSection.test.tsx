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
    "DoneRegister the import webhookImport webhook registered. Last import: 2 min ago.",
    "3Check folders and Whisparr settings" +
      "Root folder/mnt/other" +
      "Enter the path Whisparr uses for the library folder that holds this root folder." +
      "File renaming" +
      'Turn off "Rename Scenes" and "Rename Movies" in Whisparr\'s Settings → Media Management. ' +
      "Open in Whisparr" +
      "WarningMonitor New Items" +
      'Turn on "Monitor New Items" in Whisparr\'s Settings → General so that Whisparr downloads new scenes. ' +
      "Open in Whisparr",
  ]);
  expect(screen.getByRole("listitem", { current: "step" }).textContent).toMatch(/^3Check folders/);
  expect(screen.getAllByRole<HTMLAnchorElement>("link", { name: "Open in Whisparr" })[0].href).toBe(
    "http://localhost:6969/settings/mediamanagement",
  );
});

test("a missing webhook makes registering the current step, and the settings after it wait", async () => {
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
    withQueryClient(<Status webhookForm={<button type="button">Register in Whisparr</button>} />),
  );

  expect(await screen.findByRole("heading", { name: "Set up Whisparr Sync" })).toBeTruthy();
  expect(await steps()).toEqual([
    "DoneConnect to WhisparrWhisparr 3.4.0.1500 at http://whisparr:6969.",
    "2Register the import webhook" +
      "Whisparr uses the webhook to tell Cove about each import." +
      "Register in Whisparr",
    "3Check folders and Whisparr settings",
  ]);
});

test.each([
  {
    agreement: "noFileToProbeWith" as const,
    sentence:
      "Put one video in the library folder that holds this root folder, then scan the library.",
  },
  {
    agreement: null,
    sentence:
      "Add this folder in Cove's Settings → Library → Paths & Storage, or remove it from Whisparr.",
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
      `3Check folders and Whisparr settingsRoot folder/data/media${sentence}`,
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
      "Nothing answered at the Whisparr address. Start Whisparr, or correct the address." +
      "Whisparr last answered a connection test 10 min ago.",
  },
  {
    reason: "keyRejected",
    line: "Whisparr rejected the API key. Copy it from Whisparr's Settings → General. Open in Whisparr",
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
      "1Connect to Whisparr" + line + "Test connection",
      "2Register the import webhook",
      "3Check folders and Whisparr settings",
    ]);
  },
);

test("names the connected Whisparr and that it reports no issues once no check fails", async () => {
  onRoute("GET", "setup", SETUP_READY);
  render(withQueryClient(<Status />));

  expect(await screen.findByText("Whisparr Sync is set up")).toBeTruthy();
  expect(
    await screen.findByText(
      "Whisparr 3.4.0.1500 at http://whisparr:6969. Whisparr reports no issues.",
    ),
  ).toBeTruthy();
});

test("claims nothing about Whisparr's own issues when Cove could not read them", async () => {
  onRoute("GET", "setup", SETUP_READY);
  onRoute("GET", "whisparr-health", {
    outcome: "didNotReachWhisparr",
    messages: [],
  } satisfies WhisparrHealthView);
  render(withQueryClient(<Status />));

  expect(await screen.findByText("Whisparr 3.4.0.1500 at http://whisparr:6969.")).toBeTruthy();
  await waitFor(() => {
    expect(callsTo("GET", "whisparr-health")).toHaveLength(1);
  });
  expect(screen.queryByText(/Whisparr reports no issues/)).toBeNull();
});

test("Check again takes a fresh reading and shows it in place of the held one", async () => {
  const user = userEvent.setup();
  onRoute("GET", "setup", UNREACHABLE);
  onRoute("POST", "setup/check", SETUP_READY);
  render(withQueryClient(<Status />));
  await screen.findByRole("heading", { name: "Set up Whisparr Sync" });

  await user.click(screen.getByRole("button", { name: "Check again" }));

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
  onRoute("GET", "setup", UNREACHABLE);
  onRoute("POST", "setup/check", () => jsonResponse({ title: "Internal Server Error" }, 500));
  render(withQueryClient(<Status />));
  await screen.findByRole("heading", { name: "Set up Whisparr Sync" });

  await user.click(screen.getByRole("button", { name: "Check again" }));

  const failure = await screen.findByText(
    "Cove could not run the checks again. This is the last result.",
  );
  const step = screen.getByRole("listitem", { current: "step" });
  expect(step.textContent).toMatch(/^1Connect to Whisparr/);
  // Under the header that holds Check again, not at the foot of the card.
  expect(failure.compareDocumentPosition(step) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
});

test("a setup read that failed says the setup could not be checked", async () => {
  onRoute("GET", "setup", () => Promise.reject(new Error("nothing answered")));
  render(withQueryClient(<Status />));

  expect(
    await screen.findByText("Cove could not check the Whisparr Sync setup. Try again shortly."),
  ).toBeTruthy();
  expect(screen.queryByRole("list")).toBeNull();
});

// With no result on screen, a sentence about the last result would point at nothing.
test("a Check again that failed with no result on screen adds nothing about a last result", async () => {
  const user = userEvent.setup();
  onRoute("GET", "setup", () => Promise.reject(new Error("nothing answered")));
  onRoute("POST", "setup/check", () => jsonResponse({ title: "Internal Server Error" }, 500));
  render(withQueryClient(<Status />));
  await screen.findByText("Cove could not check the Whisparr Sync setup. Try again shortly.");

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
  {
    at: "the checks step",
    view: reading(
      check("connection", "passed"),
      check("callback", "passed"),
      check("renaming", "failed", "renamingOn"),
    ),
  },
  { at: "a ready setup", view: SETUP_READY },
])("at $at, Check again is in the card's header and in no step", async ({ view }) => {
  onRoute("GET", "setup", view);
  render(withQueryClient(<Status />));

  const control = await screen.findByRole("button", { name: "Check again" });
  expect(screen.getAllByRole("button", { name: "Check again" })).toHaveLength(1);
  expect(control.closest("header")).not.toBeNull();
  expect(control.closest("li")).toBeNull();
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
    sentence: "Cove could not read the webhook status.",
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
    "The webhook secret travels in the URL, where proxies can log it. To move it to a header, select Register again in Options → Import webhook.",
  );
});

test("Whisparr's health is listed under the steps, and not while the connection step is current", async () => {
  const user = userEvent.setup();
  onRoute("GET", "whisparr-health", {
    outcome: "read",
    messages: [{ level: "error", message: "Unable to communicate with SABnzbd.", wikiUrl: null }],
  } satisfies WhisparrHealthView);
  onRoute("GET", "setup", WEBHOOK_MISSING);
  onRoute("POST", "setup/check", UNREACHABLE);
  render(withQueryClient(<Status />));

  expect(await screen.findByText("Unable to communicate with SABnzbd.")).toBeDefined();
  expect(screen.getByRole("heading", { name: "Whisparr health" })).toBeDefined();

  await user.click(screen.getByRole("button", { name: "Check again" }));

  await screen.findByRole("heading", { name: "Set up Whisparr Sync" });
  expect(screen.queryByText("Unable to communicate with SABnzbd.")).toBeNull();
});
