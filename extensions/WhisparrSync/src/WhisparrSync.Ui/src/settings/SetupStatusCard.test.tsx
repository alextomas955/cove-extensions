// @vitest-environment jsdom
import { afterEach, beforeEach, expect, test, vi } from "vitest";
import { cleanup, render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { callsTo, errorAnswer, onRoute, resetHost } from "../common/lib/testHost";
import { withQueryClient } from "../common/lib/testQueryClient";
import { HEALTHY, SETUP_READY, WHISPARR_VERSION } from "../common/lib/testAnswers";
import {
  REGISTERED,
  Status,
  RENAMING_ON,
  check,
  reading,
  UNREACHABLE,
} from "./testSetupStatusCard";

vi.mock("@cove/runtime/api", () => import("../common/lib/testHost"));

beforeEach(() => {
  resetHost();
  onRoute("GET", "whisparr-health", HEALTHY);
});

afterEach(cleanup);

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
