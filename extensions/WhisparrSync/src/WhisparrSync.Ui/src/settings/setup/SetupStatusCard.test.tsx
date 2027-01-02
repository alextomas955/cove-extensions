// @vitest-environment jsdom
import { beforeEach, expect, test, vi } from "vitest";
import { render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { callsTo, errorAnswer, onRoute } from "../../common/lib/testHost";
import { answerCheckAgain } from "../../common/lib/testSetup";
import { createTestQueryClient, withQueryClient } from "@cove-extensions/ui-shared/testQueryClient";
import { FULL_ACCESS, HEALTHY, SETUP_READY, WHISPARR_VERSION } from "../../common/lib/testAnswers";
import {
  REGISTERED,
  Status,
  RENAMING_ON,
  check,
  reading,
  UNREACHABLE,
} from "./testSetupStatusCard";

beforeEach(() => onRoute("GET", "whisparr-health", HEALTHY));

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
      "Cove does not know which of its library paths this is. Enter the missing path below. If this is a folder inside a library path, add it as a library path of its own in Settings → Library → Paths & Storage, and scan one video in it." +
      "FailedFile renaming" +
      '"Automatically Rename Folders and Files" is on in Whisparr. It moves your files to other folders.' +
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
      "Imports wait until you add StashDB with its API key in Settings → Data Sources & Data → Metadata Servers. The endpoint is https://stashdb.org/graphql.",
  );

  await userEvent.click(screen.getByRole("button", { name: /^2 checks passed/ }));
  expect(screen.getAllByRole("list")[1].textContent).toBe("Whisparr connectionImport webhook");
});

test("a ready setup says first what needs the user, and last what is only a hint", async () => {
  onRoute("GET", "setup", {
    ...SETUP_READY,
    items: [
      check("connection", "passed"),
      check("titleSearch", "warning", "titleSearchOff"),
      check("metadataServer", "warning", "noMetadataServer"),
    ],
  });
  onRoute("GET", "whisparr-health", {
    outcome: "read",
    messages: [{ level: "error", message: "No root folder.", wikiUrl: null }],
  });
  onRoute("GET", "access", FULL_ACCESS);
  onRoute("POST", "/api/videos/match-results/bins", [
    { outcome: "LinkQuestioned", fromPercent: 95, count: 2 },
  ]);
  render(withQueryClient(<Status onGoToSync={() => undefined} />));
  await screen.findByRole("button", { name: "Whisparr reports 1 message" });
  await screen.findByRole("link", { name: "2 videos" });

  const text = screen.getByRole("region", { name: "Status" }).textContent;
  const places = [
    "Cove metadata server",
    "add the scenes you have to Whisparr",
    "Link in question",
    "Whisparr reports 1 message",
    "Last import",
    "Title search",
    "1 check passed",
  ].map((line) => text.indexOf(line));
  expect(places).not.toContain(-1);
  expect(places).toEqual(places.toSorted((a, b) => a - b));
});

test.each([
  {
    reason: "unreachable",
    line:
      "Cove could not reach Whisparr at http://whisparr:6969. Check the address, and that Whisparr is running. A container name works only if both containers are on the same Docker network." +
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

// The held reading is not taken again on its own, so its age tells the user how old the verdict is.
test("a ready setup says when its checks last ran", async () => {
  onRoute("GET", "setup", { ...SETUP_READY, checkedAtUtc: "2026-12-01T08:48:00Z" });
  render(withQueryClient(<Status />));

  expect(await screen.findByRole("button", { name: "10 checks passed 12 min ago" })).toBeTruthy();
});

test.each([
  {
    agreement: "noFileToProbeWith",
    sentence: "Cove needs one scanned video to find this folder. See Library paths below.",
  },
  {
    agreement: "noFileOnDisk",
    sentence:
      "Cove does not know which of its library paths this is, because it cannot find the newest videos of one of them on disk. See Library paths below.",
  },
  {
    agreement: "nothingResolved",
    sentence:
      "Cove does not know which of its library paths this is, and adds nothing to it. If it is one of them, enter its path in Whisparr under Library paths below.",
  },
] as const)(
  "a root folder that warns with agreement $agreement says what to do",
  async ({ agreement, sentence }) => {
    onRoute("GET", "setup", {
      ...SETUP_READY,
      items: [
        {
          kind: "rootFolders",
          state: "warning",
          subject: "/data/media",
          reason: "rootNotInCoveLibrary",
          agreement,
        },
      ],
    });
    render(withQueryClient(<Status />));

    await screen.findByRole("heading", { name: `Connected to Whisparr ${WHISPARR_VERSION}` });
    expect(screen.getAllByRole("list")[0].textContent).toBe(
      `WarningRoot folder/data/media${sentence}`,
    );
  },
);

test("Check again takes a fresh reading and shows it in place of the held one", async () => {
  const user = userEvent.setup();
  onRoute("GET", "setup", RENAMING_ON);
  answerCheckAgain(SETUP_READY);
  render(withQueryClient(<Status />));
  await user.click(await screen.findByRole("button", { name: "Check again" }));

  expect(
    await screen.findByRole("heading", { name: `Connected to Whisparr ${WHISPARR_VERSION}` }),
  ).toBeTruthy();
  expect(callsTo("POST", "setup/check")).toHaveLength(1);
});

test("a setting that changed during Check again is what the page shows after it", async () => {
  const user = userEvent.setup();
  onRoute("GET", "setup", RENAMING_ON);
  onRoute("POST", "setup/check", () => {
    onRoute("GET", "setup", { ...SETUP_READY, version: "5.1.0.7" });
    return RENAMING_ON;
  });
  render(withQueryClient(<Status />));
  await user.click(await screen.findByRole("button", { name: "Check again" }));

  expect(
    await screen.findByRole("heading", { name: "Connected to Whisparr 5.1.0.7" }),
  ).toBeTruthy();
});

test("coming back to the page shows what was fixed meanwhile, also while the last answer is fresh", async () => {
  const client = createTestQueryClient();
  client.setDefaultOptions({
    queries: { ...client.getDefaultOptions().queries, staleTime: Infinity },
  });
  onRoute("GET", "setup", RENAMING_ON);
  const first = render(withQueryClient(<Status />, client));
  await screen.findByRole("button", { name: "Check again" });
  first.unmount();

  onRoute("GET", "setup", SETUP_READY);
  render(withQueryClient(<Status />, client));

  expect(
    await screen.findByRole("heading", { name: `Connected to Whisparr ${WHISPARR_VERSION}` }),
  ).toBeTruthy();
});

test.each(["before", "during"])(
  "a read sent %s Check again does not replace its result",
  async (sent) => {
    const user = userEvent.setup();
    const client = createTestQueryClient();
    const readAgain = () => {
      document.dispatchEvent(new Event("visibilitychange", { bubbles: true }));
      return waitFor(() => expect(callsTo("GET", "setup")).toHaveLength(2));
    };
    onRoute("GET", "setup", RENAMING_ON);
    render(withQueryClient(<Status />, client));
    const checkAgain = await screen.findByRole("button", { name: "Check again" });

    const late = Promise.withResolvers<typeof RENAMING_ON>();
    const checked = Promise.withResolvers<typeof SETUP_READY>();
    onRoute("GET", "setup", () => late.promise);
    onRoute("POST", "setup/check", () => checked.promise);
    if (sent === "before") await readAgain();
    await user.click(checkAgain);
    if (sent === "during") await readAgain();
    onRoute("GET", "setup", SETUP_READY);
    checked.resolve(SETUP_READY);
    const connected = { name: `Connected to Whisparr ${WHISPARR_VERSION}` };
    await screen.findByRole("heading", connected);

    late.resolve(RENAMING_ON);
    await waitFor(() => expect(client.isFetching()).toBe(0));
    await new Promise((resolve) => setTimeout(resolve, 0));
    expect(screen.getByRole("heading", connected)).toBeTruthy();
  },
);

test("coming back to the browser tab shows what was fixed meanwhile", async () => {
  const client = createTestQueryClient();
  client.setDefaultOptions({
    queries: { ...client.getDefaultOptions().queries, staleTime: Infinity },
  });
  onRoute("GET", "setup", RENAMING_ON);
  render(withQueryClient(<Status />, client));
  await screen.findByRole("button", { name: "Check again" });

  onRoute("GET", "setup", SETUP_READY);
  document.dispatchEvent(new Event("visibilitychange", { bubbles: true }));

  expect(
    await screen.findByRole("heading", { name: `Connected to Whisparr ${WHISPARR_VERSION}` }),
  ).toBeTruthy();
});

test.each([
  { at: "a ready setup", setup: SETUP_READY, shown: "Connected to Whisparr 5.1.0.7" },
  {
    at: "a setup to finish",
    setup: RENAMING_ON,
    shown: "Whisparr 5.1.0.7 at http://whisparr:6969.",
  },
])("$at names the version Whisparr runs now, not the one stored at the last test", async (row) => {
  onRoute("GET", "setup", { ...row.setup, version: "5.1.0.7" });
  render(withQueryClient(<Status />));

  expect(await screen.findByText(row.shown)).toBeTruthy();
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

// The connection and webhook steps each have their own control, which tests as Check again does.
test.each([
  { at: "the connection step", answer: () => UNREACHABLE, places: [] },
  { at: "the webhook step", answer: () => WEBHOOK_MISSING, places: [] },
  { at: "the checks step", answer: () => RENAMING_ON, places: ["in the step"] },
  { at: "a ready setup", answer: () => SETUP_READY, places: ["in the card"] },
  {
    at: "a setup read that failed",
    answer: () => Promise.reject(new Error("nothing answered")),
    places: ["in the card"],
  },
])("at $at, Check again is offered: $places", async ({ answer, places }) => {
  onRoute("GET", "setup", answer);
  const client = createTestQueryClient();
  render(withQueryClient(<Status />, client));
  await waitFor(() => {
    expect(callsTo("GET", "setup")).not.toEqual([]);
    expect(client.isFetching()).toBe(0);
  });

  const step = screen.queryByRole("listitem", { current: "step" });
  expect(
    screen
      .queryAllByRole("button", { name: "Check again" })
      .map((control) => (step?.contains(control) === true ? "in the step" : "in the card")),
  ).toEqual(places);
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
