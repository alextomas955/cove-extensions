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
  setupFailing,
  setupIncomplete,
} from "../common/lib/testAnswers";
import { answerSetup } from "../common/lib/testSetup";

let opened = 0;

vi.mock("@cove-extensions/ui-shared", async (importOriginal) => {
  // The real mounter, wrapped only to count. A stand-in would decide what the reader is offered,
  // which is the thing under test.
  const real = await importOriginal<typeof import("@cove-extensions/ui-shared")>();
  return {
    ...real,
    presentOverlay: (render: Parameters<typeof real.presentOverlay>[0]) => {
      opened += 1;
      return real.presentOverlay(render);
    },
  };
});

vi.mock("@cove/runtime/api", () => import("../common/lib/testHost"));

const BATCH = "scenes/batch";

function batchPosts(): HostCall[] {
  return callsTo("POST", BATCH);
}

const { sceneBatchSelected } = await import("./whisparrBatchSelected");
const { BULK_CLOSE } = await import("../common/ui/copy");

// The rows' names, copied from the copy table.
const ADD = "Add";
const SEARCH = "Search";

const NOT_STARTED = ["Cove could not start the job", "Try again."];

function labels(): string[] {
  return screen
    .getAllByRole("menuitem")
    .map((item) => item.getAttribute("aria-label") ?? item.textContent);
}

// The heading and the body of the box the panel states a problem or a result in.
function box(): (string | null)[] {
  const stated = within(screen.getByRole("status")).getByRole("region");
  return [
    within(stated).getByRole("heading").textContent,
    within(stated).queryByRole("paragraph")?.textContent ?? null,
  ];
}

async function press(label: string): Promise<void> {
  await userEvent.click(screen.getByRole("menuitem", { name: label }));
}

async function answerDialog(label: string): Promise<void> {
  const dialog = await screen.findByRole("dialog");
  await userEvent.click(within(dialog).getByRole("button", { name: label }));
}

// The handler's promise is returned wrapped. Returned bare, this async function would await it,
// and it does not settle until the overlay is answered.
async function open(
  entityType: string,
  entityIds: number[],
): Promise<{ running: Promise<unknown> }> {
  let started: Promise<unknown> | undefined;
  act(() => {
    started = sceneBatchSelected(null, { entityType, entityIds });
  });

  if (started === undefined) throw new Error("the handler never started");
  // The panel opens at once, and its rows or its reason arrive with the setup read.
  await waitFor(() => {
    expect(screen.queryByText("Checking the Whisparr Sync setup")).toBeNull();
  });
  return { running: started };
}

async function refusedWith(reply: RouteAnswer<"POST", typeof BATCH>): Promise<(string | null)[]> {
  onRoute("POST", BATCH, reply);

  const { running } = await open("video", [1, 2]);
  await press(SEARCH);
  await answerDialog(SEARCH);
  await screen.findByRole("menuitem", { name: BULK_CLOSE });
  const stated = box();
  await press(BULK_CLOSE);
  await expect(running).resolves.toEqual({ cancelled: true });

  return stated;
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

afterEach(() => {
  opened = 0;
  document.body.innerHTML = "";
});

test("a selection that is not the videos one answers cancelled and opens nothing", async () => {
  await expect(
    sceneBatchSelected(null, { entityType: "studios", entityIds: [1] }),
  ).resolves.toEqual({ cancelled: true });

  expect(opened).toBe(0);
  expect(batchPosts()).toEqual([]);
});

test("an empty selection answers cancelled and opens nothing", async () => {
  await expect(sceneBatchSelected(null, { entityType: "video", entityIds: [] })).resolves.toEqual({
    cancelled: true,
  });

  expect(opened).toBe(0);
  expect(batchPosts()).toEqual([]);
});

test("offers the six rows in their fixed order and three groups, named with the count", async () => {
  const { running } = await open("video", [1, 2]);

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
  const { running } = await open("video", [1, 2]);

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
  const { running } = await open("video", videos(101));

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
  const { running } = await open("video", videos(100));

  expect(screen.getByRole("menuitem", { name: SEARCH }).getAttribute("aria-disabled")).toBeNull();
  await userEvent.keyboard("{Escape}");
  await running;
});

test("a selection larger than any row may act on states the limit and offers no row", async () => {
  const { running } = await open("video", videos(1001));

  expect(box()).toEqual(["Too many scenes selected", "Select 1,000 or fewer."]);
  expect(labels()).toEqual([BULK_CLOSE]);
  await press(BULK_CLOSE);
  await expect(running).resolves.toEqual({ cancelled: true });
  expect(batchPosts()).toEqual([]);
});

test("leaving without choosing answers cancelled and sends nothing", async () => {
  const { running } = await open("video", [1, 2]);
  await userEvent.keyboard("{Escape}");

  await expect(running).resolves.toEqual({ cancelled: true });
  expect(batchPosts()).toEqual([]);
});

test("a chosen row posts once, in the spelling the route binds", async () => {
  const { running } = await open("video", [7, 8]);
  await press(ADD);

  await expect(running).resolves.toEqual({});
  expect(batchPosts().map((call) => call.body)).toEqual([
    { entityType: "video", verb: "add", coveIds: [7, 8] },
  ]);
  expect(opened).toBe(1);
});

test("Remove exclusion is the undo, so it posts on the first press with no confirmation", async () => {
  const { running } = await open("video", [7, 8]);
  await press("Remove exclusion");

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
    const declined = await open("video", [7, 8]);
    await press(label);
    expect((await screen.findByRole("dialog", { name: title })).textContent).toContain(states);
    await answerDialog("Cancel");

    await expect(declined.running).resolves.toEqual({ cancelled: true });
    expect(batchPosts()).toEqual([]);

    const confirmed = await open("video", [7, 8]);
    await press(label);
    await answerDialog(label);

    await expect(confirmed.running).resolves.toEqual({});
    expect(batchPosts().map((call) => call.body)).toEqual([
      { entityType: "video", verb, coveIds: [7, 8] },
    ]);
  },
);

test("any other refusal states that the run was not started", async () => {
  const stated = await refusedWith(errorAnswer(409, CONNECTION_CHANGED));

  expect(stated).toEqual(NOT_STARTED);
});

test("a refusal whose body is not JSON states that the run was not started", async () => {
  const stated = await refusedWith(errorAnswer(502, "<html>Bad Gateway</html>"));

  expect(stated).toEqual(NOT_STARTED);
});

test("a refusal with no body states that the run was not started", async () => {
  const stated = await refusedWith(errorAnswer(400));

  expect(stated).toEqual(NOT_STARTED);
});

test("a failed setup check is stated over the selection, offers no row and posts nothing", async () => {
  answerSetup(
    setupFailing({ kind: "callback", subject: null, reason: "notRegistered", agreement: null }),
  );

  const { running } = await open("video", [1, 2]);

  expect(box()).toEqual([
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
  await press(BULK_CLOSE);
  await expect(running).resolves.toEqual({ cancelled: true });
  expect(batchPosts()).toEqual([]);
});

test("a run the route refuses for an incomplete setup states this product's own sentence", async () => {
  const stated = await refusedWith(errorAnswer(409, setupIncomplete("Import webhook")));

  expect(stated).toEqual([
    "Nothing was changed",
    "Whisparr Sync setup is not finished. Finish the setup in Settings → Extensions → Whisparr Sync.",
  ]);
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
  const held = await open("video", [1, 2]);
  expect(linksInTheBox()).toBe(links);
  await press(BULK_CLOSE);
  await held.running;

  answerSetup();
  onRoute("POST", BATCH, errorAnswer(409, setupIncomplete("Import webhook")));
  const refused = await open("video", [1, 2]);
  await press(ADD);
  await screen.findByRole("menuitem", { name: BULK_CLOSE });
  expect(linksInTheBox()).toBe(links);
  await press(BULK_CLOSE);
  await refused.running;

  const jobId = `job-access-${String(canOpenSettings)}`;
  onRoute("POST", BATCH, () => ({ jobId }));
  onRoute(
    "GET",
    `job-status/${jobId}`,
    jobStatus("failed", {
      id: jobId,
      summary: "The job stopped. The reason is in Settings → System Info → Logs.",
    }),
  );
  const { running } = await open("video", [1, 2]);
  await press(ADD);
  await running;
  await screen.findByRole("menu", { name: "Whisparr, 2 selected" }, { timeout: 3000 });
  expect(linksInTheBox()).toBe(links);
  await press(BULK_CLOSE);

  // Once for each press.
  expect(callsTo("GET", "access")).toHaveLength(3);
});

// The cards say which scene, so the line names none. Its own run id, so no run an earlier test
// started reads this one's status.
test("a run that left part of the selection unchanged states its summary over the selection", async () => {
  onRoute("POST", BATCH, () => ({ jobId: "job-partial" }));
  onRoute(
    "GET",
    "job-status/job-partial",
    jobStatus("completed", {
      id: "job-partial",
      summary: "1 scene added, 1 failed.",
      entitiesTotal: 2,
      entitiesRefused: 1,
      entitiesPassedOver: 0,
    }),
  );

  const { running } = await open("video", [7, 8]);
  await press(ADD);
  await expect(running).resolves.toEqual({});

  await screen.findByRole("menu", { name: "Whisparr, 2 selected" }, { timeout: 3000 });
  expect(box()).toEqual(["Add 2 scenes", "1 scene added, 1 failed."]);
  await press(BULK_CLOSE);
});

test("a run the setup check stopped states its summary over the selection", async () => {
  const summary = "Nothing was changed. Whisparr Sync setup is not finished.";
  onRoute("POST", BATCH, () => ({ jobId: "job-stopped" }));
  onRoute(
    "GET",
    "job-status/job-stopped",
    jobStatus("failed", {
      id: "job-stopped",
      summary,
      entitiesTotal: null,
      entitiesRefused: null,
      entitiesPassedOver: null,
    }),
  );

  const { running } = await open("video", [7, 8]);
  await press(ADD);
  await expect(running).resolves.toEqual({});

  await screen.findByRole("menu", { name: "Whisparr, 2 selected" }, { timeout: 3000 });
  expect(box()).toEqual(["Add 2 scenes", summary]);
  await press(BULK_CLOSE);
});

test("a run that only skipped scenes states its summary over the selection", async () => {
  onRoute("POST", BATCH, () => ({ jobId: "job-skipped" }));
  onRoute(
    "GET",
    "job-status/job-skipped",
    jobStatus("completed", {
      id: "job-skipped",
      summary: "1 scene unmonitored, 1 skipped.",
      entitiesTotal: 2,
      entitiesRefused: 0,
      entitiesPassedOver: 1,
    }),
  );

  const { running } = await open("video", [7, 8]);
  await press("Unmonitor");
  await expect(running).resolves.toEqual({});

  await screen.findByRole("menu", { name: "Whisparr, 2 selected" }, { timeout: 3000 });
  expect(box()).toEqual(["Unmonitor 2 scenes", "1 scene unmonitored, 1 skipped."]);
  await press(BULK_CLOSE);
});

test("a search over the whole selection says that it started", async () => {
  onRoute("POST", BATCH, () => ({ jobId: "job-searching" }));
  onRoute(
    "GET",
    "job-status/job-searching",
    jobStatus("completed", {
      id: "job-searching",
      summary: "Whisparr is searching for 2 scenes.",
      entitiesTotal: 2,
      entitiesRefused: 0,
      entitiesPassedOver: 0,
    }),
  );

  const { running } = await open("video", [7, 8]);
  await press(SEARCH);
  await answerDialog(SEARCH);
  await expect(running).resolves.toEqual({});

  await screen.findByRole("menu", { name: "Whisparr, 2 selected" }, { timeout: 3000 });
  expect(box()).toEqual(["Search 2 scenes", "Whisparr is searching for 2 scenes."]);
  await press(BULK_CLOSE);
});

test("a run whose scenes were all already in the asked-for state states nothing", async () => {
  onRoute("POST", BATCH, () => ({ jobId: "job-already" }));
  onRoute(
    "GET",
    "job-status/job-already",
    jobStatus("completed", {
      id: "job-already",
      summary: "Nothing was added. 2 scenes already in Whisparr.",
      entitiesTotal: 2,
      entitiesApplied: 2,
      entitiesRefused: 0,
      entitiesPassedOver: 0,
    }),
  );

  const { running } = await open("video", [7, 8]);
  await press(ADD);
  await expect(running).resolves.toEqual({});

  // One read waits for the end, the second reads the result.
  await waitFor(() => {
    expect(callsTo("GET", "job-status/job-already").length).toBeGreaterThanOrEqual(2);
  });
  await act(async () => {
    await new Promise((resolve) => setTimeout(resolve, 0));
  });
  expect(screen.queryByRole("menu")).toBeNull();
});
