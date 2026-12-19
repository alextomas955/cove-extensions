// @vitest-environment jsdom
// The overlay is mounted imperatively into the document rather than returned as a value, so a DOM
// and the real mounter are both needed.
import { test, expect, vi, afterEach, beforeEach } from "vitest";
import { act, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import {
  callsTo,
  type HostCall,
  hostCalls,
  jsonResponse,
  onRoute,
  resetHost,
} from "../common/lib/testHost";
import { answerSetup, SETUP_READY, setupFailing } from "../common/lib/testSetup";

vi.mock("@cove/runtime/api", () => import("../common/lib/testHost"));

const SETUP = "setup";
const BULK = "entities/bulk-monitor";

function posts(): HostCall[] {
  return callsTo("POST", BULK);
}

const { monitorSelected } = await import("./bulkMonitor");
const {
  ACTION_SEARCH_ALL_MONITORED,
  ALL_SCENES_IS_NOT_UNDONE_BY_A_LATER_SCOPE_CHANGE,
  ALL_SCENES_ADDS_THE_BACK_CATALOGUE,
  BULK_CANCEL,
  BULK_CLOSE,
  bulkSelectionIsOverTheBoundSentence,
  RUN_WAS_NOT_STARTED,
  MENU_MONITOR,
  MENU_UNMONITOR,
  SCOPE_ALL_SCENES,
  NEW_RELEASES_ONLY_EXCLUDES_OLDER_SCENES,
  SCOPE_FUTURE_SCENES,
  SEARCH_ALL_MONITORED_SPENDS_TRAFFIC_AND_DISK,
  selectionMenuHeader,
  SETUP_COULD_NOT_BE_READ,
} = await import("../common/ui/copy");

function labels(): string[] {
  return screen.getAllByRole("menuitem").map((row) => row.textContent);
}

// A row of the choice the handler opens. Found rather than got: it mounts after the setup read
// settles.
async function choose(label: string): Promise<void> {
  await userEvent.click(await screen.findByRole("menuitem", { name: label }));
}

// A button of the confirmation, which mounts once the choice has resolved.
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
  await act(() => {
    started = monitorSelected(null, { entityType, entityIds });
    return Promise.resolve();
  });

  if (started === undefined) throw new Error("the handler never started");
  return { running: started };
}

// Each test's run has its own id. A run an earlier test started is still polled in the background
// after that test ends, and on a shared id it would read this test's status and open its own panel.
let testIndex = 0;
let jobId = "";
const jobStatusRoute = () => `job-status/${jobId}`;

beforeEach(() => {
  resetHost();
  testIndex++;
  jobId = `job-${testIndex}`;
  onRoute("POST", BULK, () => jsonResponse({ jobId }, 202));
  onRoute("GET", jobStatusRoute(), { id: jobId, status: "completed" });
});

afterEach(() => {
  document.body.innerHTML = "";
});

// What the route answers a selection larger than its bound, body, media type and all.
function overTheBound(): Promise<Response> {
  const problem = {
    type: "urn:cove:extension:error:TOO_MANY_IDS",
    title: "Bad Request",
    status: 400,
    detail: "The request named more than 1000 entities.",
    code: "TOO_MANY_IDS",
    max: 1000,
  };
  return Promise.resolve(
    new Response(JSON.stringify(problem), {
      status: 400,
      headers: { "Content-Type": "application/problem+json" },
    }),
  );
}

// A refusal body carrying the instance's own words, which must not reach the reader.
function aRefusalCarryingTheInstancesWords(): Promise<Response> {
  return jsonResponse(
    {
      code: "SOMETHING_ELSE",
      message: "System.InvalidOperationException: at Whisparr.Api.V3",
    },
    500,
  );
}

// The menu describes the setup, so the read names no entity at all: a selection holds many, and the
// one that happened to be first shapes nothing.
test("the read asks for the setup and names no entity in the selection", async () => {
  answerSetup(SETUP_READY);

  const { running } = await open("studios", [7, 8, 9]);
  await choose(BULK_CANCEL);
  await running;

  expect(hostCalls[0]).toMatchObject({ method: "GET", route: SETUP, body: undefined });
  expect(hostCalls.filter((call) => call.route.startsWith("entity/"))).toEqual([]);
});

test("leaving without choosing returns the cancelled result and posts nothing", async () => {
  answerSetup(SETUP_READY);

  const { running } = await open("studios", [7]);
  expect(await screen.findByRole("menu", { name: selectionMenuHeader(1) })).toBeTruthy();
  await choose(BULK_CANCEL);

  await expect(running).resolves.toEqual({ cancelled: true });
  expect(posts()).toEqual([]);
});

test("the chosen verb and scope reach the body", async () => {
  answerSetup(SETUP_READY);

  const { running } = await open("studios", [7, 8]);
  // The confirm button carries the chosen row's label, so the same label is pressed twice.
  await choose(SCOPE_ALL_SCENES);
  await answerDialog(SCOPE_ALL_SCENES);
  await running;

  expect(posts().map((call) => call.body)).toEqual([
    { entityType: "studios", verb: "monitor", scope: "allScenes", entityIds: [7, 8] },
  ]);
});

test("unmonitoring sends its own verb and no scope", async () => {
  answerSetup(SETUP_READY);

  const { running } = await open("studios", [7]);
  await choose(MENU_UNMONITOR);
  await running;

  expect(posts().map((call) => call.body)).toEqual([
    { entityType: "studios", verb: "unmonitor", scope: null, entityIds: [7] },
  ]);
});

// The expected keys are hand-written from the wire document's request schema.
test("the posted body's keys are camelCase", async () => {
  answerSetup(SETUP_READY);

  const { running } = await open("studios", [7]);
  await choose(SCOPE_FUTURE_SCENES);
  await answerDialog(SCOPE_FUTURE_SCENES);
  await running;

  const [posted] = posts();
  expect(Object.keys(posted.body as object)).toEqual(["entityType", "verb", "scope", "entityIds"]);
});

test("a failed setup read states the reason, offers nothing and posts nothing", async () => {
  onRoute("GET", SETUP, () => Promise.reject(new Error("nothing answered")));

  const { running } = await open("studios", [7]);

  expect(await screen.findByText(SETUP_COULD_NOT_BE_READ)).toBeTruthy();
  expect(labels()).toEqual([BULK_CLOSE]);
  await choose(BULK_CLOSE);

  await expect(running).resolves.toEqual({ cancelled: true });
  expect(posts()).toEqual([]);
});

// Add all missing and reflect owned reach no bulk verb, so the overlay offers neither. The search reaches one, and reads last because it is the only row here
// that downloads.
test("offers the search row last and neither of the other two secondary actions", async () => {
  answerSetup(SETUP_READY);

  const { running } = await open("studios", [7]);

  await screen.findByRole("menu");
  expect(labels()).toEqual([
    SCOPE_FUTURE_SCENES,
    SCOPE_ALL_SCENES,
    MENU_UNMONITOR,
    ACTION_SEARCH_ALL_MONITORED,
    BULK_CANCEL,
  ]);
  await choose(BULK_CANCEL);
  await running;
});

test("a selection type this product does not address opens nothing and posts nothing", async () => {
  answerSetup(SETUP_READY);

  const running = monitorSelected(null, { entityType: "tags", entityIds: [7] });

  await expect(running).resolves.toEqual({ cancelled: true });
  expect(callsTo("GET", SETUP)).toEqual([]);
  expect(posts()).toEqual([]);
});

test("an empty selection opens nothing and posts nothing", async () => {
  answerSetup(SETUP_READY);

  const running = monitorSelected(null, { entityType: "studios", entityIds: [] });

  await expect(running).resolves.toEqual({ cancelled: true });
  expect(callsTo("GET", SETUP)).toEqual([]);
  expect(posts()).toEqual([]);
});

test("a selection over the bound is refused in this product's own sentence and resolves", async () => {
  answerSetup(SETUP_READY);
  onRoute("POST", BULK, overTheBound);

  const { running } = await open("studios", [7, 8]);
  await choose(SCOPE_FUTURE_SCENES);
  await answerDialog(SCOPE_FUTURE_SCENES);

  expect(await screen.findByText(bulkSelectionIsOverTheBoundSentence(1000))).toBeTruthy();
  expect(labels()).toEqual([BULK_CLOSE]);
  await choose(BULK_CLOSE);

  await expect(running).resolves.toEqual({ cancelled: true });
});

test("no part of the refusal body reaches the sentence the reader is shown", async () => {
  answerSetup(SETUP_READY);
  onRoute("POST", BULK, aRefusalCarryingTheInstancesWords);

  const { running } = await open("studios", [7]);
  await choose(SCOPE_FUTURE_SCENES);
  await answerDialog(SCOPE_FUTURE_SCENES);

  await screen.findByText(RUN_WAS_NOT_STARTED);
  const shown = document.body.textContent;
  expect(shown).toContain(RUN_WAS_NOT_STARTED);
  for (const word of ["InvalidOperationException", "Whisparr.Api.V3", "SOMETHING_ELSE", "500"]) {
    expect(shown, word).not.toContain(word);
  }
  await choose(BULK_CLOSE);
  await running;
});

test("any other refusal of the whole gesture returns the cancelled result", async () => {
  answerSetup(SETUP_READY);
  onRoute("POST", BULK, aRefusalCarryingTheInstancesWords);

  const { running } = await open("studios", [7]);
  await choose(SCOPE_FUTURE_SCENES);
  await answerDialog(SCOPE_FUTURE_SCENES);
  await choose(BULK_CLOSE);

  await expect(running).resolves.toEqual({ cancelled: true });
});

test("a selection the route accepts returns the success result and opens no further overlay", async () => {
  answerSetup(SETUP_READY);

  const { running } = await open("studios", [7]);
  await choose(SCOPE_FUTURE_SCENES);
  await answerDialog(SCOPE_FUTURE_SCENES);

  await expect(running).resolves.toEqual({});
  expect(document.body.textContent).toBe("");
});

test("choosing Monitor new releases over studios posts nothing until the confirmation is answered", async () => {
  answerSetup(SETUP_READY);

  const { running } = await open("studios", [7, 8]);
  await choose(SCOPE_FUTURE_SCENES);

  const dialog = await screen.findByRole("dialog");
  expect(dialog.textContent).toContain("This covers 2 studios.");
  expect(dialog.textContent).toContain(NEW_RELEASES_ONLY_EXCLUDES_OLDER_SCENES);
  expect(posts()).toEqual([]);

  await answerDialog(SCOPE_FUTURE_SCENES);
  await running;
  expect(posts().map((call) => call.body)).toEqual([
    { entityType: "studios", verb: "monitor", scope: "futureScenes", entityIds: [7, 8] },
  ]);
});

// Only a studio has a narrower scope to go back to, so only its confirmation names one.
test.each([
  {
    entityType: "studios",
    row: SCOPE_ALL_SCENES,
    covers: "This covers 2 studios.",
    namesTheScope: true,
  },
  {
    entityType: "performers",
    row: MENU_MONITOR,
    covers: "This covers 2 performers.",
    namesTheScope: false,
  },
])(
  "choosing $row over $entityType posts nothing until the confirmation is answered",
  async ({ entityType, row, covers, namesTheScope }) => {
    answerSetup(SETUP_READY);

    const { running } = await open(entityType, [7, 8]);
    await choose(row);

    const dialog = await screen.findByRole("dialog");
    expect(dialog.textContent).toContain(ALL_SCENES_ADDS_THE_BACK_CATALOGUE);
    expect(dialog.textContent).toContain(covers);
    expect(dialog.textContent.includes(ALL_SCENES_IS_NOT_UNDONE_BY_A_LATER_SCOPE_CHANGE)).toBe(
      namesTheScope,
    );
    expect(posts()).toEqual([]);

    await answerDialog(row);
    await running;
    expect(posts()).toHaveLength(1);
  },
);

test("cancelling the All-Scenes confirmation posts nothing at all", async () => {
  answerSetup(SETUP_READY);

  const { running } = await open("studios", [7, 8]);
  await choose(SCOPE_ALL_SCENES);
  await answerDialog("Cancel");

  await expect(running).resolves.toEqual({ cancelled: true });
  expect(posts()).toEqual([]);
});

test("choosing the search posts nothing until the confirmation is answered", async () => {
  answerSetup(SETUP_READY);

  const { running } = await open("studios", [7, 8]);
  await choose(ACTION_SEARCH_ALL_MONITORED);

  expect((await screen.findByRole("dialog")).textContent).toContain(
    SEARCH_ALL_MONITORED_SPENDS_TRAFFIC_AND_DISK,
  );
  expect(document.body.textContent).toContain("This covers 2 studios.");
  expect(posts()).toEqual([]);

  await answerDialog(ACTION_SEARCH_ALL_MONITORED);
  await running;

  expect(posts().map((call) => call.body)).toEqual([
    { entityType: "studios", verb: "searchAllMonitored", scope: null, entityIds: [7, 8] },
  ]);
});

test("cancelling the search confirmation posts nothing at all", async () => {
  answerSetup(SETUP_READY);

  const { running } = await open("studios", [7, 8]);
  await choose(ACTION_SEARCH_ALL_MONITORED);
  await answerDialog("Cancel");

  await expect(running).resolves.toEqual({ cancelled: true });
  expect(posts()).toEqual([]);
});

test("heads the panel with the product's name and the count, and draws no paragraph", async () => {
  answerSetup(SETUP_READY);

  const { running } = await open("studios", [7, 8, 9]);

  const menu = await screen.findByRole("menu", { name: selectionMenuHeader(3) });
  expect(menu.querySelectorAll("p")).toHaveLength(0);
  await choose(BULK_CANCEL);
  await running;
});

test("states a refusal over the selection it was refused for", async () => {
  onRoute("GET", SETUP, () => Promise.reject(new Error("nothing answered")));

  const { running } = await open("studios", [7, 8, 9]);

  const menu = await screen.findByRole("menu", { name: selectionMenuHeader(3) });
  expect(menu.textContent).toContain(SETUP_COULD_NOT_BE_READ);
  await choose(BULK_CLOSE);
  await running;
});

test("a failed setup check is stated, and nothing is offered", async () => {
  answerSetup(
    setupFailing({ kind: "connection", subject: null, reason: "notConfigured", agreement: null }),
  );

  const { running } = await open("performers", [7]);

  const link = await screen.findByRole("link", { name: "Settings → Extensions → Whisparr Sync" });
  expect(link.parentElement?.textContent).toBe(
    "Whisparr is not connected. Connect it in Settings → Extensions → Whisparr Sync.",
  );
  expect(labels()).toEqual([BULK_CLOSE]);
  await choose(BULK_CLOSE);

  await expect(running).resolves.toEqual({ cancelled: true });
  expect(posts()).toEqual([]);
});

function jobEnded(over: Record<string, unknown>) {
  return {
    id: jobId,
    status: "completed",
    progress: 1,
    subTask: null,
    error: null,
    summary: null,
    entitiesTotal: 2,
    entitiesApplied: 2,
    entitiesRefused: 0,
    entitiesPassedOver: 0,
    ...over,
  };
}

// The status is read once by the wait for the run and once more for its result.
async function runEnded(): Promise<void> {
  await waitFor(
    () => {
      expect(callsTo("GET", jobStatusRoute()).length).toBeGreaterThanOrEqual(2);
    },
    { timeout: 3000 },
  );
}

async function monitorTwoStudios(): Promise<void> {
  answerSetup(SETUP_READY);
  const { running } = await open("studios", [7, 8]);
  await choose(MENU_UNMONITOR);
  await expect(running).resolves.toEqual({});
}

test.each([
  [
    "passed over",
    jobEnded({
      entitiesApplied: 1,
      entitiesPassedOver: 1,
      summary: "1 studio unmonitored, 1 skipped.",
    }),
    "1 studio unmonitored, 1 skipped.",
  ],
  [
    "stopped short",
    jobEnded({ status: "failed" }),
    "The job stopped before it finished. The reason is in Settings → Operations → Jobs.",
  ],
])(
  "a run that left part of the selection %s states its result over the selection",
  async (_named, status, line) => {
    onRoute("GET", jobStatusRoute(), status);

    await monitorTwoStudios();

    const menu = await screen.findByRole(
      "menu",
      { name: selectionMenuHeader(2) },
      { timeout: 3000 },
    );
    expect(menu.textContent).toContain(line);
    await choose(BULK_CLOSE);
  },
);

test("a run every selected entity took states nothing once it ends", async () => {
  onRoute("GET", jobStatusRoute(), jobEnded({}));

  await monitorTwoStudios();
  await runEnded();

  expect(document.body.textContent).toBe("");
});

test("a run that ends after the reader moved to another page states nothing there", async () => {
  onRoute("GET", jobStatusRoute(), jobEnded({ entitiesApplied: 1, entitiesRefused: 1 }));
  const start = window.location.href;

  await monitorTwoStudios();
  window.history.pushState(null, "", "/studios?page=2");
  try {
    await runEnded();
    expect(document.body.textContent).toBe("");
  } finally {
    window.history.pushState(null, "", start);
  }
});
