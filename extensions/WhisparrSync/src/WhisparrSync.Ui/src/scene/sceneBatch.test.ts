// @vitest-environment jsdom
import { test, expect, afterEach, beforeEach } from "vitest";
import { act, renderHook, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import {
  callsTo,
  errorAnswer,
  type HostCall,
  neverAnswers,
  onRoute,
  type RouteAnswer,
} from "../common/lib/testHost";
import {
  CONNECTION_CHANGED,
  FULL_ACCESS,
  jobStatus,
  permissionDenial,
  setupFailing,
  setupIncomplete,
  SETUP_READY,
} from "../common/lib/testAnswers";
import {
  answerDialog,
  chooseRow,
  closeSelectionPanel,
  pressSelectionButton,
  resultOverSelection,
  statedBox,
} from "../common/lib/testSelection";
import { useSelectionResult } from "../common/lib/selectionResultStore";
import { answerSetup } from "../common/lib/testSetup";
import type { FollowedJob } from "../common/lib/run";
import type { AccessView } from "../wire";
import { sceneBatchSelected } from "./sceneBatch";
import { BULK_CLOSE } from "../common/ui/copy";

const BATCH = "scenes/batch";

function batchPosts(): HostCall[] {
  return callsTo("POST", BATCH);
}

const SYNC = "Sync my scenes";
const SEARCH = "Search";

function labels(): string[] {
  return screen
    .getAllByRole("menuitem")
    .map((item) => item.getAttribute("aria-label") ?? item.textContent);
}

// The panel opens at once, and its rows or its reason arrive with the setup read.
async function open(entityIds: number[]): Promise<{ running: Promise<unknown> }> {
  const pressed = await pressSelectionButton(sceneBatchSelected, "video", entityIds);
  await waitFor(() => expect(screen.queryByText("Checking the Whisparr Sync setup")).toBeNull());
  return pressed;
}

// A run an earlier test started is still followed, and states its result only on the page it was
// started from.
let testIndex = 0;

beforeEach(() => {
  testIndex++;
  window.history.pushState(null, "", `/videos-${String(testIndex)}`);
  answerSetup();
  onRoute("GET", "access", FULL_ACCESS);
  onRoute("POST", BATCH, () => ({ jobId: "job-1" }));
  onRoute("GET", "/api/jobs/job-1", jobStatus("completed"));
});

afterEach(async () => {
  await closeSelectionPanel();
});

test("a selection that is not the videos one answers cancelled and opens nothing", async () => {
  await expect(
    sceneBatchSelected(null, { entityType: "studios", entityIds: [1] }),
  ).resolves.toEqual({ cancelled: true });

  expect(document.body.textContent).toBe("");
  expect(batchPosts()).toEqual([]);
});

test("an empty selection answers cancelled and opens nothing", async () => {
  await expect(sceneBatchSelected(null, { entityType: "video", entityIds: [] })).resolves.toEqual({
    cancelled: true,
  });

  expect(document.body.textContent).toBe("");
  expect(batchPosts()).toEqual([]);
});

test("offers the seven rows in their fixed order and three groups, named with the count", async () => {
  const { running } = await open([1, 2]);

  expect(labels()).toEqual([
    "Sync my scenes",
    "Monitor",
    "Search",
    "Search for better files",
    "Unmonitor",
    "Remove exclusion",
    "Exclude",
  ]);
  const menu = screen.getByRole("menu", { name: "Whisparr, 2 selected" });
  expect(
    within(menu)
      .getAllByRole("separator")
      .map((separator) => separator.nextElementSibling?.getAttribute("aria-label")),
  ).toEqual(["Search", "Unmonitor"]);
  expect(screen.queryAllByRole("paragraph")).toHaveLength(0);

  await userEvent.keyboard("{Escape}");
  await running;
});

test("every row says what it does before it is pressed", async () => {
  const { running } = await open([1, 2]);

  for (const [name, description] of [
    ["Sync my scenes", "Adds your scenes to Whisparr and links your files. Nothing is downloaded."],
    ["Monitor", "Only scenes already in Whisparr. Whisparr can then download them."],
    ["Unmonitor", "Stops automatic downloads. Nothing is deleted."],
    ["Search", "Only monitored scenes. Whisparr downloads what it finds."],
    ["Search for better files", "Also for unmonitored scenes. A better file replaces the old one."],
    ["Exclude", "Whisparr stops monitoring them and does not add them again."],
    ["Remove exclusion", "Monitored studios and performers can then add and monitor them."],
  ]) {
    expect(screen.getByRole("menuitem", { name, description })).toBeDefined();
  }

  await userEvent.keyboard("{Escape}");
  await running;
});

function videos(count: number): number[] {
  return Array.from({ length: count }, (_, index) => index + 1);
}

test("a selection larger than one search may hold keeps both searches in their place, unavailable with the limit", async () => {
  const { running } = await open(videos(101));

  const limit = "Select 100 or fewer scenes to search.";
  const unavailable = screen
    .getAllByRole("menuitem")
    .filter((row) => row.getAttribute("aria-disabled") === "true");
  expect(unavailable.map((row) => row.getAttribute("aria-label"))).toEqual([
    `Search. ${limit}`,
    `Search for better files. ${limit}`,
  ]);
  expect(unavailable.map((row) => row.textContent)).toEqual([
    `Search${limit}`,
    `Search for better files${limit}`,
  ]);

  for (const row of unavailable) await userEvent.click(row);
  expect(screen.queryByRole("dialog")).toBeNull();
  await userEvent.keyboard("{Escape}");
  await expect(running).resolves.toEqual({ cancelled: true });
});

test("a selection of as many scenes as one search may hold offers the search", async () => {
  const { running } = await open(videos(100));

  expect(screen.getByRole("menuitem", { name: SEARCH }).getAttribute("aria-disabled")).toBeNull();
  await userEvent.keyboard("{Escape}");
  await running;
});

test("a selection of as many scenes as a row may act on offers the rows", async () => {
  const { running } = await open(videos(1000));

  expect(labels()).toHaveLength(7);
  await userEvent.keyboard("{Escape}");
  await running;
});

test("a selection larger than any row may act on states the limit and offers no row", async () => {
  const { running } = await open(videos(1001));

  expect(statedBox()).toEqual(["Too many scenes selected", "Select 1,000 or fewer."]);
  expect(labels()).toEqual([BULK_CLOSE]);
  await chooseRow(BULK_CLOSE);
  await expect(running).resolves.toEqual({ cancelled: true });
  expect(batchPosts()).toEqual([]);
});

test("leaving without choosing answers cancelled and sends nothing", async () => {
  const { running } = await open([1, 2]);
  await userEvent.keyboard("{Escape}");

  await expect(running).resolves.toEqual({ cancelled: true });
  expect(batchPosts()).toEqual([]);
});

test("a chosen row posts once, in the spelling the route binds", async () => {
  const { running } = await open([7, 8]);
  await chooseRow(SYNC);

  await expect(running).resolves.toEqual({});
  expect(batchPosts().map((call) => call.body)).toEqual([
    { entityType: "video", verb: "sync", coveIds: [7, 8] },
  ]);
  expect(document.body.textContent).toBe("");
});

test("Remove exclusion is the undo, so it posts on the first press with no confirmation", async () => {
  const { running } = await open([7, 8]);
  await chooseRow("Remove exclusion");

  await expect(running).resolves.toEqual({});
  expect(screen.queryByRole("dialog")).toBeNull();
  expect(batchPosts().map((call) => call.body)).toEqual([
    { entityType: "video", verb: "removeExclusion", coveIds: [7, 8] },
  ]);
});

test.each([
  {
    label: "Monitor",
    verb: "monitor",
    title: "Monitor 2 scenes",
    states:
      "Whisparr can download these scenes when your indexers have them. If it does not have your file, it downloads the scene again.",
  },
  {
    label: "Search",
    verb: "search",
    title: "Search 2 scenes",
    states:
      "Whisparr searches for the monitored scenes and downloads what it finds. If it does not have your file, it downloads the scene again.",
  },
  {
    label: "Exclude",
    verb: "exclude",
    title: "Exclude 2 scenes",
    states:
      "Whisparr stops monitoring these scenes and does not add them again, even for a monitored studio or performer. No file is deleted.\n\nYou can undo this with Remove exclusion, but that does not monitor them again, unless a monitored studio or performer adds them.",
  },
])(
  "$label is confirmed with what it does before it posts",
  async ({ label, verb, title, states }) => {
    const declined = await open([7, 8]);
    await chooseRow(label);
    expect((await screen.findByRole("dialog", { name: title })).textContent).toContain(states);
    await answerDialog("Cancel");

    await expect(declined.running).resolves.toEqual({ cancelled: true });
    expect(batchPosts()).toEqual([]);

    const confirmed = await open([7, 8]);
    await chooseRow(label);
    await answerDialog(label);

    await expect(confirmed.running).resolves.toEqual({});
    expect(batchPosts().map((call) => call.body)).toEqual([
      { entityType: "video", verb, coveIds: [7, 8] },
    ]);
  },
);

test.each([
  [
    "Monitor",
    "Whisparr can download this scene when your indexers have it. If it does not have your file, it downloads the scene again.",
  ],
  [
    "Search",
    "If this scene is monitored, Whisparr searches for it and downloads what it finds. If it does not have your file, it downloads the scene again.",
  ],
  [
    "Exclude",
    "Whisparr stops monitoring this scene and does not add it again, even for a monitored studio or performer. No file is deleted.\n\nYou can undo this with Remove exclusion, but that does not monitor it again, unless a monitored studio or performer adds it.",
  ],
])("the question of %s speaks of one scene where one is selected", async (label, states) => {
  const { running } = await open([7]);
  await chooseRow(label);

  const dialog = await screen.findByRole("dialog", { name: `${label} 1 scene` });
  expect(dialog.textContent).toContain(states);
  await answerDialog("Cancel");
  await running;
});

const PAUSED = { ...SETUP_READY, downloadsPaused: true };

// A job that waited in Cove's queue would search once the downloads are on again.
test.each([
  ["cannot open the settings", { canOpenSettings: false }],
  ["cannot change the settings", { canConfigure: false }],
])(
  "a search is neither confirmed nor sent while downloads are paused, for an account that %s",
  async (_, access) => {
    onRoute("GET", "access", { ...FULL_ACCESS, ...access });
    answerSetup(PAUSED);
    const { running } = await open([7, 8]);
    await chooseRow(SEARCH);

    await expect(running).resolves.toEqual({});
    expect(screen.queryByRole("dialog")).toBeNull();
    expect(batchPosts()).toEqual([]);
    expect(await resultOverSelection("video")).toEqual([
      "Search 2 scenes",
      "Downloads are paused, so nothing was searched. Ask someone who can change the Whisparr Sync settings to resume them.",
    ]);
  },
);

test("a new search after the pause ended takes the line of the held back one away beside the question", async () => {
  answerSetup(PAUSED);
  const heldBack = await open([7, 8]);
  await chooseRow(SEARCH);
  await heldBack.running;
  const { result } = renderHook(() => useSelectionResult("video"));
  expect(result.current?.searchHeldBack).toBe(true);
  answerSetup(SETUP_READY);

  const { running } = await open([7, 8]);
  await chooseRow(SEARCH);

  await screen.findByRole("dialog", { name: "Search 2 scenes" });
  expect(result.current).toBeNull();
  await answerDialog("Cancel");
  await running;
});

test("during a pause, only the search is not confirmed", async () => {
  answerSetup(PAUSED);

  const { running } = await open([7, 8]);
  await chooseRow("Monitor");

  await answerDialog("Cancel");
  await running;
  expect(batchPosts()).toEqual([]);
});

test("a failed setup check is stated over the selection, offers no row and posts nothing", async () => {
  answerSetup(setupFailing({ kind: "callback", reason: "notRegistered" }));

  const { running } = await open([1, 2]);

  expect(statedBox()).toEqual([
    "Whisparr Sync setup is not finished",
    "Fix the Import webhook check in Settings → Extensions → Whisparr Sync.",
  ]);
  expect(labels()).toEqual([BULK_CLOSE]);
  // The row that takes focus carries the reason, so a screen reader hears why there is no choice.
  expect(
    screen.getByRole("menuitem", {
      name: BULK_CLOSE,
      description: /^Whisparr Sync setup is not finished Fix the Import webhook check in/,
    }),
  ).toBeTruthy();
  await chooseRow(BULK_CLOSE);
  await expect(running).resolves.toEqual({ cancelled: true });
  expect(batchPosts()).toEqual([]);
});

test("a failed setup check is stated only once it is known whether the account can open the settings", async () => {
  const access = Promise.withResolvers<AccessView>();
  onRoute("GET", "access", () => access.promise);
  answerSetup(setupFailing({ kind: "callback", reason: "notRegistered" }));

  const { running } = await pressSelectionButton(sceneBatchSelected, "video", [1, 2]);
  await act(() => new Promise((resolve) => setTimeout(resolve, 0)));
  expect(callsTo("GET", "setup")).toHaveLength(1);
  expect(screen.getByRole("status").textContent).toBe("Checking the Whisparr Sync setup");

  access.resolve(FULL_ACCESS);
  await chooseRow(BULK_CLOSE);
  await running;
});

const NOT_CONFIRMED = [
  "Cove could not confirm that the job started",
  "Check Settings → Operations → Jobs.",
];

test.each<[string, RouteAnswer<"POST", typeof BATCH>, (string | null)[]]>([
  [
    "because the Whisparr address changed",
    errorAnswer(409, CONNECTION_CHANGED),
    ["Cove could not start the job", "Try again."],
  ],
  ["with a body that is not JSON", errorAnswer(502, "<html>Bad Gateway</html>"), NOT_CONFIRMED],
  [
    "for a permission the account lacks",
    errorAnswer(403, permissionDenial("com.alextomas955.whisparrsync.use")),
    ["To make changes in Whisparr, you need permission to use Whisparr Sync", null],
  ],
  [
    "for an incomplete setup",
    errorAnswer(409, setupIncomplete("Import webhook")),
    [
      "Whisparr Sync setup is not finished",
      "Finish it in Settings → Extensions → Whisparr Sync. Nothing was changed.",
    ],
  ],
])("a refusal %s is stated in this product's own words", async (_named, reply, stated) => {
  onRoute("POST", BATCH, reply);

  const { running } = await open([1, 2]);
  await chooseRow(SEARCH);
  await answerDialog(SEARCH);
  await screen.findByRole("menuitem", { name: BULK_CLOSE });
  expect(statedBox()).toEqual(stated);

  await chooseRow(BULK_CLOSE);
  await expect(running).resolves.toEqual({ cancelled: true });
});

// Cove sends an account without its settings pages to the account's own page.
test.each([
  ["links to the settings for an account that can open them", true, 1],
  ["names the settings without a link for an account that cannot open them", false, 0],
])("every sentence over the selection %s", async (_title, canOpenSettings, links) => {
  onRoute("GET", "access", {
    canChangeWhisparr: true,
    canConfigure: true,
    canOpenSettings,
    canEditVideos: true,
  });
  const linksInTheBox = () =>
    within(screen.getByRole("status")).queryAllByRole("link", { name: /^Settings → / }).length;

  answerSetup(setupFailing({ kind: "callback", reason: "notRegistered" }));
  const held = await open([1, 2]);
  expect(linksInTheBox()).toBe(links);
  await chooseRow(BULK_CLOSE);
  await held.running;

  answerSetup();
  onRoute("POST", BATCH, errorAnswer(409, setupIncomplete("Import webhook")));
  const refused = await open([1, 2]);
  await chooseRow(SYNC);
  await screen.findByRole("menuitem", { name: BULK_CLOSE });
  expect(linksInTheBox()).toBe(links);
  await chooseRow(BULK_CLOSE);
  await refused.running;

  expect(callsTo("GET", "access")).toHaveLength(2);
});

test("a sentence over the selection links nowhere when the access read fails", async () => {
  onRoute("GET", "access", errorAnswer(500));
  answerSetup(setupFailing({ kind: "callback", reason: "notRegistered" }));

  const { running } = await open([1, 2]);

  const box = within(screen.getByRole("status"));
  expect(box.getByText(/Settings → /)).toBeTruthy();
  expect(box.queryByRole("link")).toBeNull();
  await chooseRow(BULK_CLOSE);
  await running;
});

// Each run has its own id, so no earlier run reads this one's status.
let runs = 0;

function answerRun(status: FollowedJob): string {
  runs++;
  const jobId = `job-run-${String(runs)}`;
  onRoute("POST", BATCH, () => ({ jobId }));
  onRoute("GET", `/api/jobs/${jobId}`, status);
  return jobId;
}

test.each<[string, string, string, FollowedJob]>([
  [
    "left part of the selection unchanged",
    SYNC,
    "Sync 2 scenes",
    jobStatus("completed", {
      summary: "1 scene added, 1 file linked, 1 refused by Whisparr.",
      unitsFailed: 1,
      unitsSkipped: 0,
    }),
  ],
  [
    "was stopped by the setup check",
    SYNC,
    "Sync 2 scenes",
    jobStatus("failed", {
      summary: "Whisparr Sync setup is not finished. Nothing was changed.",
    }),
  ],
  [
    "only skipped scenes",
    "Unmonitor",
    "Unmonitor 2 scenes",
    jobStatus("completed", {
      summary: "1 scene unmonitored, 1 skipped.",
      unitsFailed: 0,
      unitsSkipped: 1,
    }),
  ],
  [
    "found every scene in the asked-for state already",
    SYNC,
    "Sync 2 scenes",
    jobStatus("completed", {
      unitsSucceeded: 2,
      unitsSkipped: 0,
      summary: "Whisparr already has all your scenes and files.",
    }),
  ],
])("a run that %s states its summary on the page", async (_named, row, title, status) => {
  answerRun(status);

  const { running } = await open([7, 8]);
  await chooseRow(row);
  await expect(running).resolves.toEqual({});

  expect(await resultOverSelection("video")).toEqual([title, status.summary]);
  expect(screen.queryByRole("menu")).toBeNull();
});

test("a search over the whole selection says that it started", async () => {
  const summary = "Whisparr is searching for 2 scenes.";
  answerRun(jobStatus("completed", { unitsSucceeded: 2, unitsSkipped: 0, summary }));

  const { running } = await open([7, 8]);
  await chooseRow(SEARCH);
  await answerDialog(SEARCH);
  await expect(running).resolves.toEqual({});

  expect(await resultOverSelection("video")).toEqual(["Search 2 scenes", summary]);
});

test("the result of the last run goes once the next one is sent, and stays when it is only asked about", async () => {
  answerRun(jobStatus("completed", { unitsSucceeded: 2, summary: "2 scenes unmonitored." }));
  const first = await open([7, 8]);
  await chooseRow("Unmonitor");
  await first.running;
  await resultOverSelection("video");
  const { result } = renderHook(() => useSelectionResult("video"));

  const asked = await open([7, 8]);
  await chooseRow(SEARCH);
  await answerDialog("Cancel");
  await asked.running;
  expect(result.current?.title).toBe("Unmonitor 2 scenes");

  onRoute("POST", BATCH, neverAnswers);
  await open([7, 8]);
  await chooseRow(SYNC);
  await waitFor(() => expect(result.current).toBeNull());
});

const BETTER = "Search for better files";

test.each([
  [
    [7, 8],
    "Search for better files for 2 scenes",
    'Whisparr searches once for the scenes with a file below "Upgrades until", and downloads what it finds. When Whisparr downloads a better file, it deletes the old one, even if you added it yourself. You cannot get the old file back unless "Recycling Bin" is set in Whisparr.',
  ],
  [
    [7],
    "Search for a better file for 1 scene",
    'Whisparr searches once for the scene if its file is below "Upgrades until", and downloads what it finds. When Whisparr downloads a better file, it deletes the old one, even if you added it yourself. You cannot get the old file back unless "Recycling Bin" is set in Whisparr.',
  ],
])(
  "a search for better files of %j names the file that goes before it posts",
  async (ids, title, question) => {
    const declined = await open(ids);
    await chooseRow(BETTER);
    const dialog = await screen.findByRole("dialog", { name: title });
    expect(within(dialog).getByText(question)).toBeTruthy();
    await answerDialog("Cancel");
    await expect(declined.running).resolves.toEqual({ cancelled: true });
    expect(batchPosts()).toEqual([]);

    const confirmed = await open(ids);
    await chooseRow(BETTER);
    await answerDialog(BETTER);
    await expect(confirmed.running).resolves.toEqual({});
    expect(batchPosts().map((call) => call.body)).toEqual([
      { entityType: "video", verb: "searchBetterFiles", coveIds: ids },
    ]);
  },
);

test("a search for better files is not sent while downloads are paused", async () => {
  answerSetup(PAUSED);
  const { running } = await open([7, 8]);
  await chooseRow(BETTER);

  await expect(running).resolves.toEqual({});
  expect(batchPosts()).toEqual([]);
  expect(await resultOverSelection("video")).toEqual([
    "Search for better files for 2 scenes",
    "Downloads are paused, so nothing was searched. Resume them in Settings → Extensions → Whisparr Sync.",
  ]);
});
