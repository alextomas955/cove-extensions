// @vitest-environment jsdom
// A DOM is needed because the overlay is mounted imperatively into the document rather than
// returned as a value.
import { test, expect, vi, afterEach, beforeEach } from "vitest";
import { act, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import {
  callsTo,
  errorAnswer,
  type HostCall,
  onRoute,
  resetHost,
  type RouteAnswer,
} from "../common/lib/testHost";
import {
  CONNECTION_CHANGED,
  FULL_ACCESS,
  jobStatus,
  permissionDenial,
  setupFailing,
  setupIncomplete,
} from "../common/lib/testAnswers";
import {
  answerDialog,
  chooseRow,
  closeSelectionPanel,
  pressSelectionButton,
  resultOverSelection,
  runToEnd,
  statedBox,
} from "../common/lib/testSelection";
import { answerSetup } from "../common/lib/testSetup";
import type { AccessView, BulkJobStatus } from "../wire";

vi.mock("@cove/runtime/api", () => import("../common/lib/testHost"));

const BATCH = "scenes/batch";

function batchPosts(): HostCall[] {
  return callsTo("POST", BATCH);
}

const { sceneBatchSelected } = await import("./sceneBatch");
const { BULK_CLOSE } = await import("../common/ui/copy");

// The rows' names, copied from the copy table.
const ADD = "Add";
const SEARCH = "Search";

function labels(): string[] {
  return screen
    .getAllByRole("menuitem")
    .map((item) => item.getAttribute("aria-label") ?? item.textContent);
}

// The panel opens at once, and its rows or its reason arrive with the setup read.
async function open(entityIds: number[]): Promise<{ running: Promise<unknown> }> {
  const pressed = await pressSelectionButton(sceneBatchSelected, "video", entityIds);
  await waitFor(() => {
    expect(screen.queryByText("Checking the Whisparr Sync setup")).toBeNull();
  });
  return pressed;
}

// Each test has its own page. A run an earlier test started is still followed after that test ends,
// and states its result only on the page it was started from.
let testIndex = 0;

beforeEach(() => {
  resetHost();
  testIndex++;
  window.history.pushState(null, "", `/videos?test=${String(testIndex)}`);
  answerSetup();
  onRoute("GET", "access", FULL_ACCESS);
  onRoute("POST", BATCH, () => ({ jobId: "job-1" }));
  onRoute("GET", "job-status/job-1", jobStatus("completed", { entitiesTotal: 2 }));
});

afterEach(closeSelectionPanel);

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

test("offers the six rows in their fixed order and three groups, named with the count", async () => {
  const { running } = await open([1, 2]);

  expect(labels()).toEqual([
    "Add",
    "Monitor",
    "Unmonitor",
    "Search",
    "Exclude",
    "Remove exclusion",
  ]);
  const menu = screen.getByRole("menu", { name: "Whisparr, 2 selected" });
  expect(
    within(menu)
      .getAllByRole("separator")
      .map((separator) => separator.nextElementSibling?.getAttribute("aria-label")),
  ).toEqual(["Search", "Exclude"]);
  expect(screen.queryAllByRole("paragraph")).toHaveLength(0);

  await userEvent.keyboard("{Escape}");
  await running;
});

test("every row says what it does before it is pressed", async () => {
  const { running } = await open([1, 2]);

  for (const [name, description] of [
    ["Add", "Nothing is monitored or downloaded."],
    ["Monitor", "Only scenes in Whisparr. They can download."],
    ["Unmonitor", "Stops automatic downloads. Nothing is deleted."],
    ["Search", "Only monitored scenes. Whisparr downloads what it finds."],
    ["Exclude", "Whisparr stops monitoring them and does not add them again."],
    ["Remove exclusion", "Whisparr can add them again."],
  ]) {
    expect(screen.getByRole("menuitem", { name, description })).toBeDefined();
  }

  await userEvent.keyboard("{Escape}");
  await running;
});

function videos(count: number): number[] {
  return Array.from({ length: count }, (_, index) => index + 1);
}

test("a selection larger than one search may hold keeps Search in its place, unavailable with its limit", async () => {
  const { running } = await open(videos(101));

  const search = screen.getByRole("menuitem", {
    name: "Search. Select 100 or fewer scenes to search.",
  });
  expect(search.getAttribute("aria-disabled")).toBe("true");
  expect(search.textContent).toBe("SearchSelect 100 or fewer scenes to search.");
  expect(
    screen
      .getAllByRole("menuitem")
      .filter((row) => row !== search)
      .some((row) => row.getAttribute("aria-disabled") === "true"),
  ).toBe(false);

  await userEvent.click(search);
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

  expect(labels()).toHaveLength(6);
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
  await chooseRow(ADD);

  await expect(running).resolves.toEqual({});
  expect(batchPosts().map((call) => call.body)).toEqual([
    { entityType: "video", verb: "add", coveIds: [7, 8] },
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
      "Whisparr can download these scenes when your indexers offer them. If it does not have your file, it downloads the scene again.",
  },
  {
    label: "Search",
    verb: "search",
    title: "Search 2 scenes",
    states:
      "Whisparr searches for the scenes that it monitors and downloads what it finds. If it does not have your file, it downloads the scene again.",
  },
  {
    label: "Exclude",
    verb: "exclude",
    title: "Exclude 2 scenes",
    states:
      "Whisparr stops monitoring these scenes and does not add them again, even for a monitored studio or performer. No file is deleted. Remove exclusion does not monitor them again.",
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

test("a failed setup check is stated over the selection, offers no row and posts nothing", async () => {
  answerSetup(
    setupFailing({ kind: "callback", subject: null, reason: "notRegistered", agreement: null }),
  );

  const { running } = await open([1, 2]);

  expect(statedBox()).toEqual([
    "Whisparr Sync setup is not finished",
    "The Import webhook check failed. Finish the setup in Settings → Extensions → Whisparr Sync.",
  ]);
  expect(labels()).toEqual([BULK_CLOSE]);
  // The row that takes focus carries the reason, so a screen reader hears why there is no choice.
  expect(
    screen.getByRole("menuitem", {
      name: BULK_CLOSE,
      description: /^Whisparr Sync setup is not finished The Import webhook check failed\./,
    }),
  ).toBeTruthy();
  await chooseRow(BULK_CLOSE);
  await expect(running).resolves.toEqual({ cancelled: true });
  expect(batchPosts()).toEqual([]);
});

test("a failed setup check is stated only once it is known whether the account can open the settings", async () => {
  const access = Promise.withResolvers<AccessView>();
  onRoute("GET", "access", () => access.promise);
  answerSetup(
    setupFailing({ kind: "callback", subject: null, reason: "notRegistered", agreement: null }),
  );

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

test.each<[string, RouteAnswer<"POST", typeof BATCH>, string[]]>([
  [
    "because the Whisparr address changed",
    errorAnswer(409, CONNECTION_CHANGED),
    ["Cove could not start the job", "Try again."],
  ],
  ["with a body that is not JSON", errorAnswer(502, "<html>Bad Gateway</html>"), NOT_CONFIRMED],
  [
    "for a permission the account lacks",
    errorAnswer(403, permissionDenial("extensions.configure")),
    ["Your Cove account cannot change Whisparr", "It needs permission to configure extensions."],
  ],
  [
    "for an incomplete setup",
    errorAnswer(409, setupIncomplete("Import webhook")),
    [
      "Nothing was changed",
      "Whisparr Sync setup is not finished. Finish the setup in Settings → Extensions → Whisparr Sync.",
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
  onRoute("GET", "access", { canChangeWhisparr: true, canOpenSettings });
  const linksInTheBox = () =>
    within(screen.getByRole("status")).queryAllByRole("link", { name: /^Settings → / }).length;

  answerSetup(
    setupFailing({ kind: "callback", subject: null, reason: "notRegistered", agreement: null }),
  );
  const held = await open([1, 2]);
  expect(linksInTheBox()).toBe(links);
  await chooseRow(BULK_CLOSE);
  await held.running;

  answerSetup();
  onRoute("POST", BATCH, errorAnswer(409, setupIncomplete("Import webhook")));
  const refused = await open([1, 2]);
  await chooseRow(ADD);
  await screen.findByRole("menuitem", { name: BULK_CLOSE });
  expect(linksInTheBox()).toBe(links);
  await chooseRow(BULK_CLOSE);
  await refused.running;

  const jobId = `job-access-${String(canOpenSettings)}`;
  onRoute("POST", BATCH, () => ({ jobId }));
  onRoute(
    "GET",
    `job-status/${jobId}`,
    jobStatus("failed", {
      summary: "The job stopped. The reason is in Settings → System Info → Logs.",
    }),
  );
  const { running } = await open([1, 2]);
  await chooseRow(ADD);
  await running;
  await resultOverSelection(2);
  expect(linksInTheBox()).toBe(links);
  await chooseRow(BULK_CLOSE);

  // Once for each press.
  expect(callsTo("GET", "access")).toHaveLength(3);
});

test("a sentence over the selection links nowhere when the access read fails", async () => {
  onRoute("GET", "access", errorAnswer(500));
  answerSetup(
    setupFailing({ kind: "callback", subject: null, reason: "notRegistered", agreement: null }),
  );

  const { running } = await open([1, 2]);

  const box = within(screen.getByRole("status"));
  expect(box.getByText(/Settings → /)).toBeTruthy();
  expect(box.queryByRole("link")).toBeNull();
  await chooseRow(BULK_CLOSE);
  await running;
});

// Each run has its own id, so no run an earlier test started reads this one's status.
let runs = 0;

function answerRun(status: BulkJobStatus): string {
  runs++;
  const jobId = `job-run-${String(runs)}`;
  onRoute("POST", BATCH, () => ({ jobId }));
  onRoute("GET", `job-status/${jobId}`, status);
  return jobId;
}

// The cards say which scene, so the line names none.
test.each<[string, string, string, BulkJobStatus]>([
  [
    "left part of the selection unchanged",
    ADD,
    "Add 2 scenes",
    jobStatus("completed", {
      summary: "1 scene added, 1 refused by Whisparr.",
      entitiesTotal: 2,
      entitiesRefused: 1,
      entitiesPassedOver: 0,
    }),
  ],
  [
    "was stopped by the setup check",
    ADD,
    "Add 2 scenes",
    jobStatus("failed", {
      summary: "Nothing was changed. Whisparr Sync setup is not finished.",
    }),
  ],
  [
    "only skipped scenes",
    "Unmonitor",
    "Unmonitor 2 scenes",
    jobStatus("completed", {
      summary: "1 scene unmonitored, 1 skipped.",
      entitiesTotal: 2,
      entitiesRefused: 0,
      entitiesPassedOver: 1,
    }),
  ],
])("a run that %s states its summary over the selection", async (_named, row, title, status) => {
  answerRun(status);

  const { running } = await open([7, 8]);
  await chooseRow(row);
  await expect(running).resolves.toEqual({});

  expect(await resultOverSelection(2)).toEqual([title, status.summary]);
  await chooseRow(BULK_CLOSE);
});

const EVERY_SCENE = { entitiesTotal: 2, entitiesApplied: 2, entitiesPassedOver: 0 };

test("a search over the whole selection says that it started", async () => {
  const summary = "Whisparr is searching for 2 scenes.";
  answerRun(jobStatus("completed", { ...EVERY_SCENE, summary }));

  const { running } = await open([7, 8]);
  await chooseRow(SEARCH);
  await answerDialog(SEARCH);
  await expect(running).resolves.toEqual({});

  expect(await resultOverSelection(2)).toEqual(["Search 2 scenes", summary]);
  await chooseRow(BULK_CLOSE);
});

test("a run whose scenes were all already in the asked-for state states nothing", async () => {
  const jobId = answerRun(
    jobStatus("completed", {
      ...EVERY_SCENE,
      summary: "Nothing was added. 2 scenes already in Whisparr.",
    }),
  );

  const { running } = await open([7, 8]);
  await chooseRow(ADD);
  await expect(running).resolves.toEqual({});

  await runToEnd(jobId);
  expect(screen.queryByRole("menu")).toBeNull();
});
