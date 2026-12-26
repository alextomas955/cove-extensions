// @vitest-environment jsdom
import type { ReactNode } from "react";
import { afterEach, beforeEach, expect, test, vi } from "vitest";
import { act, cleanup, render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { callsTo, errorAnswer, neverAnswers, onRoute, resetHost } from "../common/lib/testHost";
import { createTestQueryClient, withQueryClient } from "../common/lib/testQueryClient";
import {
  callbackView,
  HEALTHY,
  permissionDenial,
  SETUP_READY,
  STORED_SETTINGS,
  WHISPARR_VERSION,
} from "../common/lib/testAnswers";
import { whisparrBase } from "./addressLogic";
import { setupSteps } from "./setupStatusLogic";
import type {
  CallbackView,
  SetupCheckItem,
  SetupCheckKind,
  SetupCheckView,
  SetupSettingResult,
  WhisparrSyncSettingsView,
} from "../wire";

vi.mock("@cove/runtime/api", () => import("../common/lib/testHost"));

const { SetupStatusCard } = await import("./SetupStatusCard");
const { useSetupCheck } = await import("./useSetupCheck");

const SETTINGS: WhisparrSyncSettingsView = {
  ...STORED_SETTINGS,
  webAddress: "http://localhost:6969/",
  connection: {
    ...STORED_SETTINGS.connection,
    recordedVersion: WHISPARR_VERSION,
    lastReachableAtUtc: "2026-12-01T08:50:00Z",
  },
};

const REGISTERED = callbackView({
  coveAddress: "http://cove:5073",
  lastEventSecretPosition: "outOfBand",
  lastImportAtUtc: "2026-12-01T08:58:00Z",
});

function Status({
  webhookForm = null,
  registration = { view: REGISTERED, readFailed: false },
  onGoToSync = null,
}: Readonly<{
  webhookForm?: ReactNode;
  registration?: { view: CallbackView | null; readFailed: boolean };
  onGoToSync?: (() => void) | null;
}>) {
  const setup = useSetupCheck();
  return (
    <>
      {/* The reading on screen, so a test can wait for a later one to be drawn. */}
      <time>{setup.view?.checkedAtUtc}</time>
      <SetupStatusCard
        setup={setup}
        steps={setupSteps(setup.view?.items ?? [])}
        settings={SETTINGS}
        whisparrBase={whisparrBase(SETTINGS)}
        now={Date.parse("2026-12-01T09:00:00Z")}
        registration={registration}
        connectionControls={<button type="button">Test connection</button>}
        testAnswered={false}
        webhookForm={webhookForm}
        folderPrompts={null}
        onGoToSync={onGoToSync}
      />
    </>
  );
}

beforeEach(() => {
  resetHost();
  onRoute("GET", "whisparr-health", HEALTHY);
});

afterEach(cleanup);

function reading(...items: SetupCheckItem[]): SetupCheckView {
  return { ...SETUP_READY, ready: false, items };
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
  check("renaming", "failed", "renameFoldersOn"),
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
      check("renaming", "failed", "renameFoldersOn"),
      check("callback", "passed"),
      check("monitorNewItems", "warning", "monitorNewItemsOff"),
    ),
  );
  render(withQueryClient(<Status />));

  expect(await screen.findByRole("heading", { name: "Set up Whisparr Sync" })).toBeTruthy();
  expect(await steps()).toEqual([
    `DoneConnect to WhisparrWhisparr ${WHISPARR_VERSION} at http://whisparr:6969.`,
    "DoneLet Whisparr tell Cove about downloadsWhisparr reaches Cove at http://cove:5073.",
    "3FailedCheck folders and Whisparr settings" +
      "FailedRoot folder/mnt/other" +
      "Cove does not know which of its library paths this is. Enter the missing path below." +
      "FailedFile renaming" +
      '"Automatically Rename Folders and Files" is on in Whisparr. It moves linked files out of the folders Cove made for them.' +
      "Turn it off" +
      "WarningMonitor New Items" +
      'Turn on "Monitor New Items" in Whisparr\'s Settings → General (opens in a new tab) so that Whisparr downloads new scenes.' +
      "Check again",
  ]);
  expect(screen.getByRole("listitem", { current: "step" }).textContent).toMatch(
    /^3FailedCheck folders/,
  );
  expect(screen.getByRole<HTMLAnchorElement>("link", { name: /Settings → General/ }).href).toBe(
    "http://localhost:6969/settings/general",
  );
});

const BY_HAND = {
  renameFolders:
    'Select "Show Advanced" and turn off "Automatically Rename Folders and Files" in Whisparr\'s Settings → Media Management (opens in a new tab). It moves linked files out of the folders Cove made for them.',
  hardLinks:
    'Turn on "Use Hardlinks instead of Copy" in Whisparr\'s Settings → Media Management (opens in a new tab).',
};

const SETTINGS_LEFT = [
  {
    setting: "renameFolders",
    failing: check("renaming", "failed", "renameFoldersOn"),
    button: "Turn it off",
    says: 'Cove turned off "Automatically Rename Folders and Files" in Whisparr.',
  },
  {
    setting: "hardLinks",
    failing: check("hardLinks", "failed", "hardLinksOff"),
    button: "Turn it on",
    says: 'Cove turned on "Use Hardlinks instead of Copy" in Whisparr.',
  },
] as const;

const leaving = (failing: SetupCheckItem) =>
  reading(check("connection", "passed"), check("callback", "passed"), failing);

test.each(SETTINGS_LEFT)(
  "$button changes $setting in Whisparr, reads the setup again and moves focus to what came of it",
  async ({ setting, failing, button, says }) => {
    const user = userEvent.setup();
    onRoute("GET", "setup", leaving(failing));
    onRoute("POST", "setup/setting", (): SetupSettingResult => {
      onRoute("GET", "setup", SETUP_READY);
      return { outcome: "done" };
    });
    render(withQueryClient(<Status />));

    await user.click(await screen.findByRole("button", { name: button }));

    expect(
      await screen.findByRole("heading", { name: `Connected to Whisparr ${WHISPARR_VERSION}` }),
    ).toBeTruthy();
    expect(callsTo("POST", "setup/setting").map((call) => call.body)).toEqual([{ setting }]);
    await waitFor(() => {
      expect(document.activeElement?.textContent).toBe(says);
    });
  },
);

test.each(SETTINGS_LEFT)(
  "a Whisparr that refuses the $setting change gets the steps to do it by hand",
  async ({ setting, failing, button }) => {
    const user = userEvent.setup();
    onRoute("GET", "setup", leaving(failing));
    onRoute("POST", "setup/setting", { outcome: "refused" });
    render(withQueryClient(<Status />));

    await user.click(await screen.findByRole("button", { name: button }));

    const step = screen.getByRole("listitem", { current: "step" });
    await waitFor(() => {
      expect(step.textContent).toContain(
        `${BY_HAND[setting]}${button}Whisparr refused the change. Nothing was changed.`,
      );
    });
  },
);

test.each([
  {
    named: "Whisparr does not answer",
    answer: { outcome: "notAnswered" },
    says: "Cove could not reach Whisparr. Check that Whisparr is running.",
  },
  {
    named: "Cove fails",
    answer: errorAnswer(500),
    says: "Cove could not finish the change. Try again.",
  },
] as const)("where $named, the button stays and the check says why", async ({ answer, says }) => {
  const user = userEvent.setup();
  onRoute("GET", "setup", RENAMING_ON);
  onRoute("POST", "setup/setting", answer);
  render(withQueryClient(<Status />));

  await user.click(await screen.findByRole("button", { name: "Turn it off" }));

  expect(await screen.findByText(says)).toBeTruthy();
  expect(screen.getByRole("button", { name: "Turn it off" })).toBeTruthy();
});

test("what came of a change is said in the check it was made for alone", async () => {
  const user = userEvent.setup();
  onRoute(
    "GET",
    "setup",
    reading(
      check("connection", "passed"),
      check("callback", "passed"),
      ...SETTINGS_LEFT.map(({ failing }) => failing),
    ),
  );
  onRoute("POST", "setup/setting", { outcome: "notAnswered" });
  render(withQueryClient(<Status />));

  await user.click(await screen.findByRole("button", { name: "Turn it on" }));

  const said = await screen.findByText(
    "Cove could not reach Whisparr. Check that Whisparr is running.",
  );
  expect(said.closest("li")?.textContent).toContain("Hard links");
});

test("why a change was not made stays through later readings, until the check changes", async () => {
  const user = userEvent.setup();
  const client = createTestQueryClient();
  const takeReading = async (view: SetupCheckView, checkedAtUtc: string) => {
    onRoute("GET", "setup", { ...view, checkedAtUtc });
    await act(() => client.invalidateQueries());
    await screen.findByText(checkedAtUtc);
  };
  onRoute("GET", "setup", RENAMING_ON);
  onRoute("POST", "setup/setting", (): SetupSettingResult => {
    onRoute("GET", "setup", UNREACHABLE);
    return { outcome: "notAnswered" };
  });
  render(withQueryClient(<Status />, client));
  await user.click(await screen.findByRole("button", { name: "Turn it off" }));
  const why = "Cove could not reach Whisparr. Check that Whisparr is running.";
  await screen.findByText(why);

  await takeReading(UNREACHABLE, "2026-12-01T08:59:30Z");
  expect(screen.getByText(why)).toBeTruthy();

  await takeReading(RENAMING_ON, "2026-12-01T08:59:40Z");
  expect(screen.queryByText(why)).toBeNull();
  expect(screen.getByRole("button", { name: "Turn it off" })).toBeTruthy();

  // Whisparr stopping a second time is not about the change.
  await takeReading(UNREACHABLE, "2026-12-01T08:59:50Z");
  expect(screen.queryByText(why)).toBeNull();
});

// Cove's own client retries a failed read once.
test("a setup reading refused after a change is not asked for a second time", async () => {
  const user = userEvent.setup();
  const client = createTestQueryClient();
  client.setDefaultOptions({ queries: { retry: 1, retryDelay: 0 } });
  const change = Promise.withResolvers<SetupSettingResult>();
  onRoute("GET", "setup", RENAMING_ON);
  onRoute("POST", "setup/setting", () => change.promise);
  render(withQueryClient(<Status />, client));
  await user.click(await screen.findByRole("button", { name: "Turn it off" }));
  await screen.findByRole("button", { name: /^Turn it off\. / });

  onRoute("GET", "setup", errorAnswer(403, permissionDenial("videos.read")));
  change.resolve({ outcome: "done" });

  await waitFor(() => {
    expect(screen.queryByRole("button", { name: /^Turn it off/ })).toBeNull();
  });
  expect(callsTo("GET", "setup")).toHaveLength(2);
});

test("why a change was not made goes once the button is pressed again", async () => {
  const user = userEvent.setup();
  onRoute("GET", "setup", RENAMING_ON);
  onRoute("POST", "setup/setting", { outcome: "notAnswered" });
  render(withQueryClient(<Status />));
  const button = await screen.findByRole("button", { name: "Turn it off" });
  await user.click(button);
  await screen.findByText(/^Cove could not reach Whisparr/);

  onRoute("POST", "setup/setting", neverAnswers);
  await user.click(button);

  expect(screen.queryByText(/^Cove could not reach Whisparr/)).toBeNull();
});

test("a Whisparr that stopped sends the card back to connecting, and focus goes to why", async () => {
  const user = userEvent.setup();
  onRoute("GET", "setup", RENAMING_ON);
  onRoute("POST", "setup/setting", (): SetupSettingResult => {
    onRoute("GET", "setup", UNREACHABLE);
    return { outcome: "notAnswered" };
  });
  render(withQueryClient(<Status />));

  await user.click(await screen.findByRole("button", { name: "Turn it off" }));

  await waitFor(() => {
    expect(document.activeElement?.textContent).toBe(
      "Cove could not reach Whisparr. Check that Whisparr is running.",
    );
  });
  expect(screen.queryByRole("button", { name: "Turn it off" })).toBeNull();
});

test("a change that landed though its answer was lost is reported as made", async () => {
  const user = userEvent.setup();
  onRoute("GET", "setup", RENAMING_ON);
  onRoute("POST", "setup/setting", () => {
    onRoute("GET", "setup", {
      ...SETUP_READY,
      items: [check("connection", "passed"), check("renaming", "passed")],
    });
    return errorAnswer(502, "<html>Bad Gateway</html>");
  });
  render(withQueryClient(<Status />));

  await user.click(await screen.findByRole("button", { name: "Turn it off" }));

  expect(
    await screen.findByText(
      'Cove turned off "Automatically Rename Folders and Files" in Whisparr.',
    ),
  ).toBeTruthy();
  expect(screen.queryByText(/could not finish the change/)).toBeNull();
});

// The browser reads the setup again when the person comes back from Whisparr's own page.
test("a refused change keeps its steps through a later reading, until the check passes", async () => {
  const user = userEvent.setup();
  const client = createTestQueryClient();
  onRoute("GET", "setup", RENAMING_ON);
  onRoute("POST", "setup/setting", { outcome: "refused" });
  render(withQueryClient(<Status />, client));
  await user.click(await screen.findByRole("button", { name: "Turn it off" }));
  await screen.findByText(/Whisparr refused the change/);

  const later = { ...RENAMING_ON, checkedAtUtc: "2026-12-01T08:59:30Z" };
  onRoute("GET", "setup", later);
  await act(() => client.invalidateQueries());
  expect(callsTo("GET", "setup")).toHaveLength(3);
  expect(screen.getByRole("listitem", { current: "step" }).textContent).toContain(
    BY_HAND.renameFolders,
  );

  onRoute("GET", "setup", {
    ...SETUP_READY,
    checkedAtUtc: "2026-12-01T08:59:50Z",
    items: [check("connection", "passed"), check("renaming", "passed")],
  });
  await act(() => client.invalidateQueries());
  await screen.findByRole("heading", { name: `Connected to Whisparr ${WHISPARR_VERSION}` });
  expect(screen.queryByText(/refused the change|Cove turned off/)).toBeNull();
});

test("what came of a change goes once the checks run again", async () => {
  const user = userEvent.setup();
  onRoute("GET", "setup", RENAMING_ON);
  onRoute("POST", "setup/setting", { outcome: "refused" });
  onRoute("POST", "setup/check", { ...RENAMING_ON, checkedAtUtc: "2026-12-01T08:59:30Z" });
  render(withQueryClient(<Status />));
  await user.click(await screen.findByRole("button", { name: "Turn it off" }));
  await screen.findByText(/Whisparr refused the change/);

  await user.click(screen.getByRole("button", { name: "Check again" }));

  await waitFor(() => {
    expect(screen.queryByText(/Whisparr refused the change/)).toBeNull();
  });
  expect(screen.getByRole("button", { name: "Turn it off" })).toBeTruthy();
});

test("an account that cannot change Whisparr gets the steps to do it by hand and no button", async () => {
  onRoute("GET", "access", { canChangeWhisparr: false, canOpenSettings: true });
  onRoute("GET", "setup", RENAMING_ON);
  render(withQueryClient(<Status />));

  await waitFor(() => {
    expect(screen.getByRole("listitem", { current: "step" }).textContent).toContain(
      BY_HAND.renameFolders,
    );
  });
  expect(screen.queryByRole("button", { name: "Turn it off" })).toBeNull();
});

test("a Whisparr with no root folder yet lists adding one as the next thing to do, not as a failure", async () => {
  onRoute(
    "GET",
    "setup",
    reading(
      check("connection", "passed"),
      check("callback", "passed"),
      check("rootFolders", "failed", "noRootFolders"),
    ),
  );
  render(withQueryClient(<Status />));

  expect(await screen.findByRole("heading", { name: "Set up Whisparr Sync" })).toBeTruthy();
  expect((await steps())[2]).toBe(
    "3Check folders and Whisparr settings" +
      "Root folder" +
      "Add a root folder in Whisparr's Settings → Media Management (opens in a new tab)." +
      "Check again",
  );
});

test("a missing webhook makes connecting Whisparr to Cove the current step, and the settings after it wait", async () => {
  onRoute(
    "GET",
    "setup",
    reading(
      check("connection", "passed"),
      check("renaming", "failed", "renameFoldersOn"),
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
    `DoneConnect to WhisparrWhisparr ${WHISPARR_VERSION} at http://whisparr:6969.`,
    "2Let Whisparr tell Cove about downloadsConnect Whisparr to Cove",
    "3Check folders and Whisparr settings",
  ]);
});

test.each([
  {
    agreement: "noFileToProbeWith" as const,
    sentence: "Cove needs one scanned video to find this folder. See Library paths below.",
    marks: { step: "3", check: "" },
  },
  {
    agreement: "probeCouldNotBeRead" as const,
    sentence: "Cove could not read Whisparr's answer about this folder.",
    marks: { step: "3Failed", check: "Failed" },
  },
  {
    agreement: null,
    sentence:
      "Add this folder in Settings → Library → Paths & Storage, or remove it from Whisparr's root folders.",
    marks: { step: "3Failed", check: "Failed" },
  },
])(
  "a root folder no library path holds, with agreement $agreement, says what to do",
  async ({ agreement, sentence, marks }) => {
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
      `${marks.step}Check folders and Whisparr settings${marks.check}Root folder/data/media${sentence}Check again`,
    );
  },
);

test("a ready setup shows no steps and lists each warning with what to change", async () => {
  onRoute("GET", "setup", {
    ...SETUP_READY,
    items: [
      check("connection", "passed"),
      check("metadataServer", "warning", "noMetadataServer"),
      check("callback", "passed"),
    ],
  });
  render(withQueryClient(<Status />));

  expect(
    await screen.findByRole("heading", { name: `Connected to Whisparr ${WHISPARR_VERSION}` }),
  ).toBeTruthy();
  expect(screen.queryByRole("listitem", { current: "step" })).toBeNull();
  expect(screen.getAllByRole("list")[0].textContent).toBe(
    "WarningCove metadata server" +
      "Cove holds imports until you add a metadata server in Settings → Data Sources & Data → Metadata Servers. The endpoint is https://stashdb.org/graphql for StashDB, or https://theporndb.net/graphql for ThePornDB.",
  );

  await userEvent.click(screen.getByRole("button", { name: /^2 checks passed/ }));
  expect(screen.getAllByRole("list")[1].textContent).toBe("Whisparr connectionImport webhook");
});

test.each([
  {
    reason: "unreachable",
    line:
      "Whisparr did not answer at http://whisparr:6969. Check that it is running." +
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

    expect(await screen.findByRole("heading", { name: "Whisparr Sync has stopped" })).toBeTruthy();
    expect(await steps()).toEqual([
      "1FailedConnect to Whisparr" + line + "Test connection",
      "2Let Whisparr tell Cove about downloads",
      "3Check folders and Whisparr settings",
    ]);
  },
);

test("a connection that fails before the webhook was ever registered is still a setup to finish", async () => {
  onRoute("GET", "setup", UNREACHABLE);
  render(
    withQueryClient(
      <Status
        registration={{ view: { ...REGISTERED, status: "notCheckedYet" }, readFailed: false }}
      />,
    ),
  );

  await screen.findByRole("listitem", { current: "step" });
  expect(screen.getByRole("heading", { name: "Set up Whisparr Sync" })).toBeDefined();
});

// The held reading is not taken again on its own, so a Whisparr that stopped since still reads as
// set up. Its age is what tells the reader how old that verdict is.
test("a ready setup says when its checks last ran", async () => {
  onRoute("GET", "setup", { ...SETUP_READY, checkedAtUtc: "2026-12-01T08:48:00Z" });
  render(withQueryClient(<Status />));

  expect(await screen.findByRole("button", { name: "9 checks passed 12 min ago" })).toBeTruthy();
});

test("Check again takes a fresh reading and shows it in place of the held one", async () => {
  const user = userEvent.setup();
  onRoute("GET", "setup", RENAMING_ON);
  onRoute("POST", "setup/check", SETUP_READY);
  render(withQueryClient(<Status />));
  await user.click(await screen.findByRole("button", { name: "Check again" }));

  expect(
    await screen.findByRole("heading", { name: `Connected to Whisparr ${WHISPARR_VERSION}` }),
  ).toBeTruthy();
  expect(callsTo("POST", "setup/check")).toHaveLength(1);
  // The fresh reading replaces the held one, so the list is not read a second time.
  expect(callsTo("GET", "setup")).toHaveLength(1);
});

test("a Check again that failed says so and keeps the last result on screen", async () => {
  const user = userEvent.setup();
  onRoute("GET", "setup", RENAMING_ON);
  onRoute("POST", "setup/check", errorAnswer(500));
  render(withQueryClient(<Status />));
  await user.click(await screen.findByRole("button", { name: "Check again" }));

  const failure = await screen.findByText(
    "Cove could not run the checks again. This is the last result.",
  );
  const step = screen.getByRole("listitem", { current: "step" });
  expect(step.textContent).toMatch(/^3FailedCheck folders/);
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
  onRoute("POST", "setup/check", errorAnswer(500));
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
  { at: "a ready setup", answer: () => SETUP_READY },
  { at: "a setup read that failed", answer: () => Promise.reject(new Error("nothing answered")) },
])("at $at, Check again is offered once", async ({ answer }) => {
  onRoute("GET", "setup", answer);
  render(withQueryClient(<Status />));

  expect(await screen.findAllByRole("button", { name: "Check again" })).toHaveLength(1);
});

test.each([
  {
    named: "an import that arrived",
    registration: { view: REGISTERED, readFailed: false },
    sentence: "Last import: 2 min ago.",
  },
  {
    named: "no import yet",
    registration: { view: { ...REGISTERED, lastImportAtUtc: null }, readFailed: false },
    sentence: "No import yet.",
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

    await screen.findByRole("heading", { name: `Connected to Whisparr ${WHISPARR_VERSION}` });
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
    "The webhook secret is in the URL, where proxies can log it. To move it to a header, select Try this address in Connection → Import webhook.",
  );
});

test("until a library sync has run, the status leads to it in place of the line that no import came", async () => {
  onRoute("GET", "setup", SETUP_READY);
  const goToSync = vi.fn();
  render(
    withQueryClient(
      <Status
        registration={{ view: { ...REGISTERED, lastImportAtUtc: null }, readFailed: false }}
        onGoToSync={goToSync}
      />,
    ),
  );

  const link = await screen.findByRole("link", { name: "add the scenes you have to Whisparr" });
  expect(link.closest("p")?.textContent).toBe("Next: add the scenes you have to Whisparr.");
  expect(screen.queryByText("No import yet.")).toBeNull();

  await userEvent.click(link);
  expect(goToSync).toHaveBeenCalledOnce();
});
