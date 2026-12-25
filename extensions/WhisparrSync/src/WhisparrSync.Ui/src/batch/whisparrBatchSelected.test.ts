// @vitest-environment jsdom
// A DOM is needed because the overlay is mounted imperatively into the document rather than
// returned as a value.
import { test, expect, vi, afterEach, beforeEach } from "vitest";
import { act, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { callsTo, type HostCall, jsonResponse, onRoute, resetHost } from "../common/lib/testHost";
import { answerSetup, setupFailing } from "../common/lib/testSetup";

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

// Sent in the media type the server writes a refusal in, which the client reads on a path of its own.
function tooMany(code: string, max?: number): Promise<Response> {
  const problem = {
    type: `urn:cove:extension:error:${code}`,
    title: "Bad Request",
    status: 400,
    detail:
      max === undefined
        ? "The request named too many videos."
        : `The request named more than ${String(max)} videos.`,
    code,
    ...(max === undefined ? {} : { max }),
  };
  return Promise.resolve(
    new Response(JSON.stringify(problem), {
      status: 400,
      headers: { "Content-Type": "application/problem+json" },
    }),
  );
}

const { sceneBatchSelected } = await import("./whisparrBatchSelected");
const {
  batchSearchIsOverTheBoundSentence,
  BULK_CLOSE,
  bulkSelectionIsOverTheBoundSentence,
  RUN_WAS_NOT_STARTED,
  SETUP_INCOMPLETE_REFUSED,
} = await import("../common/ui/copy");

// The rows' names, copied from the copy table.
const ADD = "Add";
const SEARCH = "Search";

function labels(): string[] {
  return screen
    .getAllByRole("menuitem")
    .map((item) => item.getAttribute("aria-label") ?? item.textContent);
}

// The panel the menu sits in, which also holds the sentence it states.
function panelText(): string {
  return screen.getByRole("menu").parentElement?.textContent ?? "";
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

async function refusedWith(reply: () => Promise<Response>): Promise<string> {
  onRoute("POST", BATCH, reply);

  const { running } = await open("video", [1, 2]);
  await press(SEARCH);
  await answerDialog(SEARCH);
  await screen.findByRole("menuitem", { name: BULK_CLOSE });
  const stated = panelText();
  await press(BULK_CLOSE);
  await expect(running).resolves.toEqual({ cancelled: true });

  return stated;
}

beforeEach(() => {
  resetHost();
  answerSetup();
  onRoute("POST", BATCH, () => jsonResponse({ jobId: "job-1" }, 202));
  onRoute("GET", "job-status/job-1", { id: "job-1", status: "completed", entitiesTotal: 2 });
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
      .map((separator) => separator.nextElementSibling?.textContent),
  ).toEqual(["Search", "Exclude"]);
  expect(screen.queryAllByRole("paragraph")).toHaveLength(0);

  await userEvent.keyboard("{Escape}");
  await running;
});

test("Add and Monitor each say what they leave alone", async () => {
  const { running } = await open("video", [1, 2]);

  expect(
    screen.getByRole("menuitem", {
      name: "Add",
      description: "Nothing is monitored or downloaded.",
    }),
  ).toBeDefined();
  expect(
    screen.getByRole("menuitem", {
      name: "Monitor",
      description: "Only scenes that are in Whisparr are monitored.",
    }),
  ).toBeDefined();

  await userEvent.keyboard("{Escape}");
  await running;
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
    states:
      "This covers 2 scenes. Whisparr monitors each one it has and downloads it when your indexers offer it.",
  },
  {
    label: "Search",
    verb: "search",
    states:
      "This covers 2 scenes. Whisparr searches for each selected scene that it monitors and downloads what it finds. That uses indexer traffic and disk.",
  },
  {
    label: "Exclude",
    verb: "exclude",
    states:
      "This covers 2 scenes. Whisparr does not add an excluded scene again, even for a monitored studio or performer. To undo this, select the scenes and select Remove exclusion.",
  },
])("$label is confirmed with what it does before it posts", async ({ label, verb, states }) => {
  const declined = await open("video", [7, 8]);
  await press(label);
  expect((await screen.findByRole("dialog")).textContent).toContain(states);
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
});

test("a refusal at the shipped bound states the sentence naming that bound", async () => {
  const stated = await refusedWith(() => tooMany("TOO_MANY_IDS", 1000));

  expect(stated).toContain(bulkSelectionIsOverTheBoundSentence(1000));
});

test("a refusal at the search bound states the sentence naming its own lower limit", async () => {
  const stated = await refusedWith(() => tooMany("TOO_MANY_SEARCH_IDS", 100));

  expect(stated).toContain(batchSearchIsOverTheBoundSentence(100));
  expect(stated).not.toContain(bulkSelectionIsOverTheBoundSentence(1000));
  // The chooser, the confirmation, and the chooser again to state the refusal.
  expect(opened).toBe(3);
});

test("the sentence names the bound the route refused above, not one this bundle holds", async () => {
  const stated = await refusedWith(() => tooMany("TOO_MANY_IDS", 250));

  expect(stated).toContain(bulkSelectionIsOverTheBoundSentence(250));
  expect(stated).not.toContain(bulkSelectionIsOverTheBoundSentence(1000));
});

test("a bound the refusal does not name states the plain refusal", async () => {
  const stated = await refusedWith(() => tooMany("TOO_MANY_IDS"));

  expect(stated).toContain(RUN_WAS_NOT_STARTED);
});

test("any other refusal states that the run was not started", async () => {
  const stated = await refusedWith(() =>
    jsonResponse(
      {
        code: "SOMETHING_ELSE",
        message: "System.InvalidOperationException: at Whisparr.Api.V3",
      },
      500,
    ),
  );

  expect(stated).toContain(RUN_WAS_NOT_STARTED);
  expect(stated).not.toContain("System.InvalidOperationException");
});

test("a refusal whose body is not JSON states that the run was not started", async () => {
  const stated = await refusedWith(() =>
    Promise.resolve(
      new Response("<html>Bad Gateway</html>", {
        status: 502,
        headers: { "Content-Type": "text/html" },
      }),
    ),
  );

  expect(stated).toContain(RUN_WAS_NOT_STARTED);
});

test("a refusal whose body names no code states that the run was not started", async () => {
  const stated = await refusedWith(() => jsonResponse({ message: "no code here" }, 400));

  expect(stated).toContain(RUN_WAS_NOT_STARTED);
});

test("a refusal whose code is not a string states that the run was not started", async () => {
  const stated = await refusedWith(() => jsonResponse({ code: 429 }, 400));

  expect(stated).toContain(RUN_WAS_NOT_STARTED);
});

test("a failed setup check is stated over the selection, offers no row and posts nothing", async () => {
  answerSetup(
    setupFailing({ kind: "callback", subject: null, reason: "notRegistered", agreement: null }),
  );

  const { running } = await open("video", [1, 2]);

  const sentence =
    "Whisparr Sync setup is not finished. The Import webhook check failed. Finish the setup in Settings → Extensions → Whisparr Sync.";
  expect(panelText()).toContain(sentence);
  expect(labels()).toEqual([BULK_CLOSE]);
  // The row that takes focus carries the reason, so a screen reader hears why there is no choice.
  expect(screen.getByRole("menuitem", { name: BULK_CLOSE, description: sentence })).toBeTruthy();
  await press(BULK_CLOSE);
  await expect(running).resolves.toEqual({ cancelled: true });
  expect(batchPosts()).toEqual([]);
});

test("a run the route refuses for an incomplete setup states this product's own sentence", async () => {
  const stated = await refusedWith(() =>
    Promise.resolve(
      new Response(
        JSON.stringify({
          type: "urn:cove:extension:error:SETUP_INCOMPLETE",
          title: "Conflict",
          status: 409,
          detail:
            "Nothing was changed. Whisparr Sync setup is not finished. The Import webhook check failed. Finish the setup in Settings → Extensions → Whisparr Sync.",
          code: "SETUP_INCOMPLETE",
        }),
        { status: 409, headers: { "Content-Type": "application/problem+json" } },
      ),
    ),
  );

  expect(stated).toContain(SETUP_INCOMPLETE_REFUSED);
  expect(stated).not.toContain("The Import webhook check failed.");
});

// The cards say which scene, so the line names none. Its own run id, so no run an earlier test
// started reads this one's status.
test("a run that left part of the selection unchanged states its summary over the selection", async () => {
  onRoute("POST", BATCH, () => jsonResponse({ jobId: "job-partial" }, 202));
  onRoute("GET", "job-status/job-partial", {
    id: "job-partial",
    status: "completed",
    summary: "1 scene added, 1 failed.",
    entitiesTotal: 2,
    entitiesRefused: 1,
    entitiesPassedOver: 0,
  });

  const { running } = await open("video", [7, 8]);
  await press(ADD);
  await expect(running).resolves.toEqual({});

  const menu = await screen.findByRole("menu", { name: "Whisparr, 2 selected" }, { timeout: 3000 });
  expect(menu.parentElement?.textContent).toContain("1 scene added, 1 failed.");
  await press(BULK_CLOSE);
});

// The host reports no counts for a run that reached no scene.
test("a run the setup check stopped states its summary over the selection", async () => {
  const summary = "Nothing was changed. Whisparr Sync setup is not finished.";
  onRoute("POST", BATCH, () => jsonResponse({ jobId: "job-stopped" }, 202));
  onRoute("GET", "job-status/job-stopped", {
    id: "job-stopped",
    status: "completed",
    summary,
    entitiesTotal: null,
    entitiesRefused: null,
    entitiesPassedOver: null,
  });

  const { running } = await open("video", [7, 8]);
  await press(ADD);
  await expect(running).resolves.toEqual({});

  const menu = await screen.findByRole("menu", { name: "Whisparr, 2 selected" }, { timeout: 3000 });
  expect(menu.parentElement?.textContent).toContain(summary);
  await press(BULK_CLOSE);
});

// The host counts a scene already in the asked-for state as skipped.
test("a run whose unchanged scenes were all already in that state states nothing", async () => {
  onRoute("POST", BATCH, () => jsonResponse({ jobId: "job-already" }, 202));
  onRoute("GET", "job-status/job-already", {
    id: "job-already",
    status: "completed",
    summary: "0 scenes added, 2 already in Whisparr.",
    entitiesTotal: 2,
    entitiesRefused: 0,
    entitiesPassedOver: 2,
  });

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
