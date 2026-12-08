// @vitest-environment jsdom
// A DOM is needed because what is under test is what a mounted hook sends, not what a helper
// returns.
import { test, expect, vi, beforeEach, afterEach } from "vitest";
import { act, cleanup, renderHook, waitFor } from "@testing-library/react";

import { callsTo, hostCalls, onRoute, resetHost } from "../common/lib/testHost";
import { jsonResponse } from "../common/lib/testResponses";
import { createTestQueryClient, withQueryClient } from "../common/lib/testQueryClient";
import type { MissingPageView } from "../wire";

vi.mock("@cove/runtime/api", () => import("../common/lib/testHost"));

const { useMissing } = await import("./useMissing");
const { DEFAULT_MISSING_VIEW } = await import("./missingUrlLogic");

const FIRST_SCENE = "023bacff-8d1d-4f27-bac5-bdaf833f5616";
const SECOND_SCENE = "3c0a6b21-9f7d-4c58-a3e2-71b0d4f5e8a9";

const MISSING = "entity/studio/42/missing";
const STARTED = { jobId: "job-1", refusal: "none" };

function pageAnswer(page: number, cards: string[] = []): MissingPageView {
  return {
    cards: cards.map((providerSceneId) => ({
      providerSceneId,
      title: "A Scene",
      releaseDate: null,
      coverUrl: null,
      sceneUrl: null,
      studioName: null,
      description: null,
      performers: [],
      tags: [],
      performerCount: 0,
      tagCount: 0,
      state: "notAdded",
    })),
    catalogueSize: 0,
    sizeIsLowerBound: false,
    instanceCatalogueCount: 0,
    providerCatalogueCount: null,
    page,
    perPage: 40,
    lastPage: 3,
    rangeFrom: 0,
    rangeTo: 0,
    refusal: "none",
    facets: [],
    sorts: [],
    sortInForce: "DATE",
    providerName: "a source",
  };
}

beforeEach(() => {
  resetHost();
  onRoute("GET", MISSING, pageAnswer(1));
  onRoute("POST", `${MISSING}/bulk-monitor`, STARTED);
  onRoute("POST", `${MISSING}/monitor-all`, STARTED);
  onRoute("POST", `${MISSING}/${FIRST_SCENE}/monitor`, { state: "monitored", refusal: "none" });
  onRoute("POST", `${MISSING}/${FIRST_SCENE}/search`, { state: "monitored", refusal: "none" });
});

afterEach(cleanup);

function mount(coveId = 42, page = 1) {
  const client = createTestQueryClient();
  return renderHook(
    (props: { coveId: number; page: number }) =>
      useMissing("studio", props.coveId, { ...DEFAULT_MISSING_VIEW, page: props.page }),
    {
      initialProps: { coveId, page },
      wrapper: ({ children }) => withQueryClient(children, client),
    },
  );
}

async function mounted(coveId = 42) {
  const hook = mount(coveId);
  await waitFor(() => {
    expect(hook.result.current.state.view).not.toBeNull();
  });
  return hook;
}

const posted = () => hostCalls.filter((call) => call.method === "POST");

test("the selection asks for the bulk route and carries exactly the ticked scenes", async () => {
  const { result } = await mounted();

  act(() => {
    result.current.pressSelection("monitor", [FIRST_SCENE, SECOND_SCENE]);
  });

  await waitFor(() => {
    expect(posted()).toHaveLength(1);
  });
  expect(posted()[0].route).toBe("entity/studio/42/missing/bulk-monitor");
  expect(posted()[0].body).toEqual({
    providerSceneIds: [FIRST_SCENE, SECOND_SCENE],
    verb: "monitor",
  });
});

// The same route and the same selection, differing only in the verb, so a reader who ticked a page
// and changed their mind is not sent to another surface to undo it.
test("unmonitoring the selection asks the same route with the other verb", async () => {
  const { result } = await mounted();

  act(() => {
    result.current.pressSelection("unmonitor", [FIRST_SCENE, SECOND_SCENE]);
  });

  await waitFor(() => {
    expect(posted()).toHaveLength(1);
  });
  expect(posted()[0].route).toBe("entity/studio/42/missing/bulk-monitor");
  expect(posted()[0].body).toEqual({
    providerSceneIds: [FIRST_SCENE, SECOND_SCENE],
    verb: "unmonitor",
  });
});

// The entity route registers the scenes the library holds, and every scene on this tab is one it
// does not, so a call from here would act on the opposite set.
test("nothing the tab sends reaches the whole-entity route", async () => {
  const { result } = await mounted();

  act(() => {
    result.current.pressSelection("monitor", [FIRST_SCENE, SECOND_SCENE]);
    result.current.pressCard("monitor", FIRST_SCENE);
    result.current.pressCard("search", FIRST_SCENE);
    result.current.refresh();
  });

  await waitFor(() => {
    expect(posted()).toHaveLength(3);
  });
  expect(hostCalls.filter((call) => call.route.endsWith("add-all-missing"))).toEqual([]);
});

// A refusal names no job, and a wait for an absent job ends on the next microtask. Taking that
// path puts the toolbar back at rest and wipes the reason the press just produced, before the
// reader who pressed it can read it.
test("a refused monitor-all keeps its reason instead of going back to rest", async () => {
  onRoute("POST", `${MISSING}/monitor-all`, { jobId: null, refusal: "noInstanceConnected" });
  const { result } = await mounted();

  act(() => {
    result.current.monitorAll();
  });

  await waitFor(() => {
    expect(result.current.state.bulk).toEqual({ kind: "refused", refusal: "noInstanceConnected" });
  });
});

// The control on the case above: a press that named a job is still waiting, so a state left at
// rest there would not tell a wiped refusal from an unstarted run.
test("a monitor-all that named a job is waiting rather than refused", async () => {
  const { result } = await mounted();

  act(() => {
    result.current.monitorAll();
  });

  await waitFor(() => {
    expect(result.current.state.bulk).toEqual({ kind: "started", jobId: "job-1" });
  });
});

// A read in flight over content keeps the content, so the grid never blanks between pages.
test("keeps the previous page on screen while the next one is read", async () => {
  let releaseSecond: () => void = () => undefined;
  onRoute("GET", MISSING, (call) =>
    call.query.get("page") === "2"
      ? new Promise<Response>((resolve) => {
          releaseSecond = () => void jsonResponse(pageAnswer(2)).then(resolve);
        })
      : jsonResponse(pageAnswer(1)),
  );
  const hook = await mounted();

  hook.rerender({ coveId: 42, page: 2 });

  await waitFor(() => {
    expect(callsTo("GET", MISSING).map((call) => call.query.get("page"))).toEqual(["1", "2"]);
  });
  expect(hook.result.current.state.view?.page).toBe(1);
  expect(hook.result.current.state.read).toEqual({
    reading: true,
    failed: false,
    hasContent: true,
  });

  act(() => {
    releaseSecond();
  });
  await waitFor(() => {
    expect(hook.result.current.state.view?.page).toBe(2);
  });
});

test("does not keep another entity's page on screen while this one is read", async () => {
  onRoute("GET", "entity/studio/43/missing", () => new Promise<Response>(() => undefined));
  const hook = await mounted();

  hook.rerender({ coveId: 43, page: 1 });

  await waitFor(() => {
    expect(callsTo("GET", "entity/studio/43/missing")).toHaveLength(1);
  });
  expect(hook.result.current.state.view).toBeNull();
  expect(hook.result.current.state.read).toEqual({
    reading: true,
    failed: false,
    hasContent: false,
  });
});

// The pill holds what the press answered until the read it set off lands, then follows that read.
test("a card press that took reads the page again and gives way to it", async () => {
  onRoute("GET", MISSING, pageAnswer(1, [FIRST_SCENE]));
  const { result } = await mounted();

  act(() => {
    result.current.pressCard("monitor", FIRST_SCENE);
  });

  await waitFor(() => {
    expect(callsTo("GET", MISSING)).toHaveLength(2);
  });
  await waitFor(() => {
    expect(result.current.state.cardActions[FIRST_SCENE]).toEqual({
      inFlight: null,
      optimistic: null,
      refusal: null,
      failed: false,
    });
  });
});
