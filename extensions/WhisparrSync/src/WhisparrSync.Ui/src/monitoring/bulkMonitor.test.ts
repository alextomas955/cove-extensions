// @vitest-environment jsdom
// The overlay is mounted imperatively into the document rather than returned as a value, so a DOM
// and the real mounter are both needed.
import { test, expect, vi, afterEach, beforeEach } from "vitest";
import { act } from "react";

import { callsTo, hostCalls, onRoute, resetHost, type HostCall } from "../common/lib/testHost";
import { jsonResponse } from "../common/lib/testResponses";
import { press as pressControl } from "../common/lib/testRender";
import type { WhisparrCapability, WhisparrConnectionOffer } from "../wire";

// The host dialog resolves only inside a running Cove. The stand-in draws the same two buttons,
// because what a press of each sends is under test.
vi.mock("./hostComponents", async () => {
  const { createElement } = await import("react");
  return {
    ConfirmDialog: ({
      title,
      message,
      confirmLabel,
      onConfirm,
      onCancel,
    }: {
      title: string;
      message: string;
      confirmLabel: string;
      onConfirm: () => void;
      onCancel: () => void;
    }) =>
      createElement("div", { role: "dialog", "aria-label": title }, [
        createElement("p", { key: "message" }, message),
        createElement(
          "button",
          { key: "confirm", type: "button", onClick: onConfirm },
          confirmLabel,
        ),
        createElement("button", { key: "cancel", type: "button", onClick: onCancel }, "Cancel"),
      ]),
  };
});

vi.mock("@cove/runtime/api", () => import("../common/lib/testHost"));

const OFFER = "connection/offer";
const BULK = "entities/bulk-monitor";

function posts(): HostCall[] {
  return callsTo("POST", BULK);
}

const { monitorSelected } = await import("./bulkMonitor");
const {
  ACTION_SEARCH_ALL_MONITORED,
  ALL_SCENES_MARKS_THE_BACK_CATALOGUE,
  BULK_ACTIONS_COULD_NOT_BE_OFFERED,
  BULK_CANCEL,
  BULK_CLOSE,
  bulkSelectionIsOverTheBoundSentence,
  RUN_WAS_NOT_STARTED,
  CAP_UNAVAILABLE_ON_THIS_GENERATION,
  MENU_UNMONITOR,
  SCOPE_ALL_SCENES,
  SCOPE_FUTURE_SCENES,
  SEARCH_ALL_MONITORED_SPENDS_TRAFFIC_AND_DISK,
  selectionMenuHeader,
} = await import("../common/ui/copy");

// The capabilities these tests grant a healthy entity, which are the ones this menu reads.
const MENU_CAPABILITIES: WhisparrCapability[] = [
  "outOfBandCallbackSecret",
  "monitorStudio",
  "monitorPerformer",
  "registerMissingScenes",
  "reflectOwnedFiles",
  "searchMonitored",
];

function offerOf(over: Partial<WhisparrConnectionOffer> = {}): WhisparrConnectionOffer {
  return {
    generation: "v3",
    capabilities: MENU_CAPABILITIES,
    configured: true,
    scopeChangeIsRetroactive: false,
    ...over,
  };
}

function answering(offer: WhisparrConnectionOffer): void {
  onRoute("GET", OFFER, offer);
}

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
    started = monitorSelected(null, { entityType, entityIds });
    return Promise.resolve();
  });

  if (started === undefined) throw new Error("the handler never started");
  return { running: started };
}

beforeEach(() => {
  resetHost();
  onRoute("POST", BULK, () => jsonResponse({ jobId: "job-1" }, 202));
  onRoute("GET", "job-status/job-1", { id: "job-1", status: "completed" });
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

// The menu describes the connection, so the read names no entity at all: a selection holds many,
// and the one that happened to be first shapes nothing.
test("the read names the connection and no entity in the selection", async () => {
  answering(offerOf());

  const { running } = await open("studios", [7, 8, 9]);
  await press(BULK_CANCEL);
  await running;

  expect(hostCalls[0]).toMatchObject({ method: "GET", route: OFFER, body: undefined });
  expect(hostCalls.filter((call) => call.route.startsWith("entity/"))).toEqual([]);
});

test("leaving without choosing returns the cancelled result and posts nothing", async () => {
  answering(offerOf());

  const { running } = await open("studios", [7]);
  expect(document.body.textContent).toContain(selectionMenuHeader(1));
  await press(BULK_CANCEL);

  await expect(running).resolves.toEqual({ cancelled: true });
  expect(posts()).toEqual([]);
});

test("the chosen verb and scope reach the body", async () => {
  answering(offerOf());

  const { running } = await open("studios", [7, 8]);
  // The confirm button carries the chosen row's label, so the same label is pressed twice.
  await press(SCOPE_ALL_SCENES);
  await press(SCOPE_ALL_SCENES);
  await running;

  expect(posts().map((call) => call.body)).toEqual([
    { entityType: "studios", verb: "monitor", scope: "allScenes", entityIds: [7, 8] },
  ]);
});

test("unmonitoring sends its own verb and no scope", async () => {
  answering(offerOf());

  const { running } = await open("studios", [7]);
  await press(MENU_UNMONITOR);
  await running;

  expect(posts().map((call) => call.body)).toEqual([
    { entityType: "studios", verb: "unmonitor", scope: null, entityIds: [7] },
  ]);
});

// The expected keys are hand-written from the wire document's request schema.
test("the posted body's keys are camelCase", async () => {
  answering(offerOf());

  const { running } = await open("studios", [7]);
  await press(SCOPE_FUTURE_SCENES);
  await running;

  const [posted] = posts();
  expect(Object.keys(posted.body as object)).toEqual(["entityType", "verb", "scope", "entityIds"]);
});

test("a failed capability read states the reason, offers nothing and posts nothing", async () => {
  onRoute("GET", OFFER, () => Promise.reject(new Error("nothing answered")));

  const { running } = await open("studios", [7]);

  expect(document.body.textContent).toContain(BULK_ACTIONS_COULD_NOT_BE_OFFERED);
  expect(labels()).toEqual([BULK_CLOSE]);
  await press(BULK_CLOSE);

  await expect(running).resolves.toEqual({ cancelled: true });
  expect(posts()).toEqual([]);
});

test("a verb absent from the held list is not offered", async () => {
  answering(
    offerOf({
      generation: "v2",
      capabilities: ["monitorStudio"],
      scopeChangeIsRetroactive: true,
    }),
  );

  const { running } = await open("performers", [7]);

  expect(document.body.textContent).toContain(CAP_UNAVAILABLE_ON_THIS_GENERATION);
  expect(labels()).toEqual([BULK_CLOSE]);
  await press(BULK_CLOSE);

  await expect(running).resolves.toEqual({ cancelled: true });
  expect(posts()).toEqual([]);
});

// Add all missing and reflect owned reach no bulk verb, so the overlay offers neither even with
// every capability held. The search reaches one, and reads last because it is the only row here
// that downloads.
test("offers the search row last and neither of the other two secondary actions", async () => {
  answering(offerOf());

  const { running } = await open("studios", [7]);

  expect(labels()).toEqual([
    SCOPE_FUTURE_SCENES,
    SCOPE_ALL_SCENES,
    MENU_UNMONITOR,
    ACTION_SEARCH_ALL_MONITORED,
    BULK_CANCEL,
  ]);
  await press(BULK_CANCEL);
  await running;
});

test("a selection type this product does not address opens nothing and posts nothing", async () => {
  answering(offerOf());

  const running = monitorSelected(null, { entityType: "tags", entityIds: [7] });

  await expect(running).resolves.toEqual({ cancelled: true });
  expect(callsTo("GET", OFFER)).toEqual([]);
  expect(posts()).toEqual([]);
});

test("an empty selection opens nothing and posts nothing", async () => {
  answering(offerOf());

  const running = monitorSelected(null, { entityType: "studios", entityIds: [] });

  await expect(running).resolves.toEqual({ cancelled: true });
  expect(callsTo("GET", OFFER)).toEqual([]);
  expect(posts()).toEqual([]);
});

test("a selection over the bound is refused in this product's own sentence and resolves", async () => {
  answering(offerOf());
  onRoute("POST", BULK, overTheBound);

  const { running } = await open("studios", [7, 8]);
  await press(SCOPE_FUTURE_SCENES);

  expect(document.body.textContent).toContain(bulkSelectionIsOverTheBoundSentence(1000));
  expect(labels()).toEqual([BULK_CLOSE]);
  await press(BULK_CLOSE);

  await expect(running).resolves.toEqual({ cancelled: true });
});

test("no part of the refusal body reaches the sentence the reader is shown", async () => {
  answering(offerOf());
  onRoute("POST", BULK, aRefusalCarryingTheInstancesWords);

  const { running } = await open("studios", [7]);
  await press(SCOPE_FUTURE_SCENES);

  const shown = document.body.textContent;
  expect(shown).toContain(RUN_WAS_NOT_STARTED);
  for (const word of ["InvalidOperationException", "Whisparr.Api.V3", "SOMETHING_ELSE", "500"]) {
    expect(shown, word).not.toContain(word);
  }
  await press(BULK_CLOSE);
  await running;
});

test("any other refusal of the whole gesture returns the cancelled result", async () => {
  answering(offerOf());
  onRoute("POST", BULK, aRefusalCarryingTheInstancesWords);

  const { running } = await open("studios", [7]);
  await press(SCOPE_FUTURE_SCENES);
  await press(BULK_CLOSE);

  await expect(running).resolves.toEqual({ cancelled: true });
});

test("a selection the route accepts returns the success result and opens no second overlay", async () => {
  answering(offerOf());

  const { running } = await open("studios", [7]);
  await press(SCOPE_FUTURE_SCENES);

  await expect(running).resolves.toEqual({});
  expect(document.body.textContent).toBe("");
});

test("choosing All Scenes posts nothing until the confirmation is answered", async () => {
  answering(offerOf());

  const { running } = await open("studios", [7, 8]);
  await press(SCOPE_ALL_SCENES);

  expect(document.body.textContent).toContain(ALL_SCENES_MARKS_THE_BACK_CATALOGUE);
  expect(document.body.textContent).toContain("This covers 2 entities.");
  expect(posts()).toEqual([]);

  await press(SCOPE_ALL_SCENES);
  await running;
  expect(posts()).toHaveLength(1);
});

test("cancelling the All-Scenes confirmation posts nothing at all", async () => {
  answering(offerOf());

  const { running } = await open("studios", [7, 8]);
  await press(SCOPE_ALL_SCENES);
  await press(BULK_CANCEL);

  await expect(running).resolves.toEqual({ cancelled: true });
  expect(posts()).toEqual([]);
});

test("choosing the search posts nothing until the confirmation is answered", async () => {
  answering(offerOf());

  const { running } = await open("studios", [7, 8]);
  await press(ACTION_SEARCH_ALL_MONITORED);

  expect(document.body.textContent).toContain(SEARCH_ALL_MONITORED_SPENDS_TRAFFIC_AND_DISK);
  expect(document.body.textContent).toContain("This covers 2 entities.");
  expect(posts()).toEqual([]);

  await press(ACTION_SEARCH_ALL_MONITORED);
  await running;

  expect(posts().map((call) => call.body)).toEqual([
    { entityType: "studios", verb: "searchAllMonitored", scope: null, entityIds: [7, 8] },
  ]);
});

test("cancelling the search confirmation posts nothing at all", async () => {
  answering(offerOf());

  const { running } = await open("studios", [7, 8]);
  await press(ACTION_SEARCH_ALL_MONITORED);
  await press(BULK_CANCEL);

  await expect(running).resolves.toEqual({ cancelled: true });
  expect(posts()).toEqual([]);
});

test("the narrower scope and the unmonitor row are posted with no confirmation at all", async () => {
  answering(offerOf());

  const { running } = await open("studios", [7]);
  await press(SCOPE_FUTURE_SCENES);
  await running;

  expect(posts()).toHaveLength(1);
});

test("heads the panel with the product's name and the count, and draws no paragraph", async () => {
  answering(offerOf());

  const { running } = await open("studios", [7, 8, 9]);

  expect(document.querySelector('[role="menu"]')?.getAttribute("aria-label")).toBe(
    selectionMenuHeader(3),
  );
  expect(document.querySelectorAll('[role="menu"] p')).toHaveLength(0);
  await press(BULK_CANCEL);
  await running;
});

test("states a refusal over the selection it was refused for", async () => {
  onRoute("GET", OFFER, () => Promise.reject(new Error("nothing answered")));

  const { running } = await open("studios", [7, 8, 9]);

  expect(document.querySelector('[role="menu"]')?.getAttribute("aria-label")).toBe(
    selectionMenuHeader(3),
  );
  expect(document.body.textContent).toContain(BULK_ACTIONS_COULD_NOT_BE_OFFERED);
  await press(BULK_CLOSE);
  await running;
});
