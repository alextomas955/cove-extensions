// @vitest-environment jsdom
// A DOM is needed because the overlay is mounted imperatively into the document rather than
// returned as a value.
import { test, expect, vi, afterEach, beforeEach } from "vitest";
import { act } from "react";

import { callsTo, onRoute, resetHost, type HostCall } from "../common/lib/testHost";
import { jsonResponse } from "../common/lib/testResponses";
import { press as pressControl } from "../common/lib/testRender";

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
  BULK_CANCEL,
  bulkSelectionIsOverTheBoundSentence,
  RUN_WAS_NOT_STARTED,
  MENU_ADD,
  MENU_EXCLUDE,
  MENU_MONITOR,
  MENU_UNMONITOR,
  SCENE_SEARCH,
  selectionMenuHeader,
} = await import("../common/ui/copy");

function buttons(): HTMLButtonElement[] {
  return [...document.querySelectorAll("button")];
}

function labels(): string[] {
  return buttons().map((button) => button.textContent);
}

async function press(label: string): Promise<void> {
  const button = buttons().find((candidate) => candidate.textContent === label);
  if (button === undefined) {
    throw new Error(`no button reads "${label}"; the overlay offers ${JSON.stringify(labels())}`);
  }
  await pressControl(button);
}

// The handler's promise is returned wrapped. Returned bare, this async function would await it,
// and it does not settle until the overlay is answered.
async function open(
  entityType: string,
  entityIds: number[],
): Promise<{ running: Promise<unknown> }> {
  let started: Promise<unknown> | undefined;
  await act(() => {
    started = sceneBatchSelected(null, { entityType, entityIds });
    return Promise.resolve();
  });

  if (started === undefined) throw new Error("the handler never started");
  return { running: started };
}

async function refusedWith(reply: () => Promise<Response>): Promise<string> {
  onRoute("POST", BATCH, reply);

  const { running } = await open("video", [1, 2]);
  await press(SCENE_SEARCH);
  const stated = document.body.textContent;
  await press("Close");
  await expect(running).resolves.toEqual({ cancelled: true });

  return stated;
}

beforeEach(() => {
  resetHost();
  onRoute("POST", BATCH, () => jsonResponse({ jobId: "job-1" }, 202));
  onRoute("GET", "job-status/job-1", { id: "job-1", status: "completed" });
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

test("offers the five rows in their fixed order, headed by the count", async () => {
  const { running } = await open("video", [1, 2]);

  expect(labels()).toEqual([
    MENU_ADD,
    MENU_MONITOR,
    MENU_UNMONITOR,
    SCENE_SEARCH,
    MENU_EXCLUDE,
    BULK_CANCEL,
  ]);
  expect(document.querySelector('[role="menu"]')?.getAttribute("aria-label")).toBe(
    selectionMenuHeader(2),
  );
  expect(document.querySelectorAll('[role="menu"] p')).toHaveLength(0);

  await press(BULK_CANCEL);
  await running;
});

test("leaving without choosing answers cancelled and sends nothing", async () => {
  const { running } = await open("video", [1, 2]);
  await press(BULK_CANCEL);

  await expect(running).resolves.toEqual({ cancelled: true });
  expect(batchPosts()).toEqual([]);
});

test("a chosen row posts once, in the spelling the route binds", async () => {
  const { running } = await open("video", [7, 8]);
  await press(MENU_EXCLUDE);

  await expect(running).resolves.toEqual({});
  expect(batchPosts().map((call) => call.body)).toEqual([
    { entityType: "video", verb: "exclude", coveIds: [7, 8] },
  ]);
  expect(opened).toBe(1);
});

test("a refusal at the shipped bound states the sentence naming that bound", async () => {
  const stated = await refusedWith(() => tooMany("TOO_MANY_IDS", 1000));

  expect(stated).toContain(bulkSelectionIsOverTheBoundSentence(1000));
});

test("a refusal at the search bound states the sentence naming its own lower limit", async () => {
  const stated = await refusedWith(() => tooMany("TOO_MANY_SEARCH_IDS", 100));

  expect(stated).toContain(batchSearchIsOverTheBoundSentence(100));
  expect(stated).not.toContain(bulkSelectionIsOverTheBoundSentence(1000));
  // The same overlay, reopened: once to offer the rows and once to state the refusal.
  expect(opened).toBe(2);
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
