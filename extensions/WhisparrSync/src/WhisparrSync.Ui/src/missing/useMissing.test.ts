// @vitest-environment jsdom
// A DOM is needed because what is under test is what a mounted hook sends, not what a helper
// returns.
import { test, expect, vi, beforeEach, afterEach } from "vitest";
import { act, cleanup, renderHook, waitFor } from "@testing-library/react";

import {
  callsTo,
  errorAnswer,
  hostCalls,
  neverAnswers,
  onRoute,
  resetHost,
} from "../common/lib/testHost";
import {
  missingCard,
  missingPage,
  monitoringRefused,
  monitoringView,
  permissionDenial,
} from "../common/lib/testAnswers";
import { createTestQueryClient, withQueryClient } from "../common/lib/testQueryClient";
import type { Sent } from "../common/lib/testRoutes";
import { answerSetupReadAgain } from "../common/lib/testSetup";
import type { EntityMonitoringView, MissingBulkEnqueued, MissingPageView } from "../wire";

vi.mock("@cove/runtime/api", () => import("../common/lib/testHost"));

const { useMissing } = await import("./useMissing");

const FIRST_SCENE = "023bacff-8d1d-4f27-bac5-bdaf833f5616";
const SECOND_SCENE = "3c0a6b21-9f7d-4c58-a3e2-71b0d4f5e8a9";

const MISSING = "entity/studio/42/missing";
const STARTED: MissingBulkEnqueued = { jobId: "job-1", refusal: "none" };

function pageAnswer(...cards: string[]): Sent<MissingPageView> {
  return missingPage({ cards: cards.map((providerSceneId) => missingCard({ providerSceneId })) });
}

beforeEach(() => {
  resetHost();
  onRoute("GET", MISSING, pageAnswer());
  onRoute("POST", `${MISSING}/bulk-monitor`, STARTED);
  onRoute("POST", `${MISSING}/monitor-all`, STARTED);
  onRoute("POST", `${MISSING}/unmonitor-all`, STARTED);
  onRoute("POST", `${MISSING}/${FIRST_SCENE}/monitor`, {
    state: "monitored",
    refusal: "none",
    searchIsWithWhisparr: false,
    goneQualityProfile: null,
    libraryPath: null,
  });
  onRoute("POST", `${MISSING}/${FIRST_SCENE}/search`, {
    state: "monitored",
    refusal: "none",
    searchIsWithWhisparr: true,
    goneQualityProfile: null,
    libraryPath: null,
  });
});

afterEach(() => {
  cleanup();
  vi.useRealTimers();
});

function mount(coveId = 42, page = 1) {
  const client = createTestQueryClient();
  return renderHook(
    (props: { coveId: number; page: number }) =>
      useMissing("studio", props.coveId, {
        q: "",
        page: props.page,
        perPage: 40,
        sort: null,
        filters: {},
      }),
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

test("the selection asks for the bulk route with exactly the ticked scenes, and reads nothing first", async () => {
  const { result } = await mounted();
  const before = hostCalls.length;

  act(() => {
    result.current.pressSelection("monitor", [FIRST_SCENE, SECOND_SCENE]);
  });

  await waitFor(() => {
    expect(posted()).toHaveLength(1);
  });
  expect(hostCalls.slice(before), "a read ran between the press and the enqueue").toHaveLength(1);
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
  answerSetupReadAgain();
  const { result } = await mounted();

  act(() => {
    result.current.pressSelection("monitor", [FIRST_SCENE, SECOND_SCENE]);
    result.current.pressCard("monitor", FIRST_SCENE);
    result.current.pressCard("search", FIRST_SCENE);
    result.current.refresh();
  });

  await waitFor(() => {
    expect(posted()).toHaveLength(4);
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
    result.current.markAll("monitor");
  });

  await waitFor(() => {
    expect(result.current.state.bulk.kind).toBe("refused");
  });
});

// A landed read puts the selection's outcome back at rest, so a read on the interval would wipe a
// refusal before the reader has read it.
test("a refusal the selection states holds back the reads Whisparr's arriving scenes start", async () => {
  vi.useFakeTimers({ shouldAdvanceTime: true });
  onRoute(
    "GET",
    "entity/studio/42/monitoring",
    monitoringView({ monitored: true, scope: "allScenes", readsCatalogue: true }),
  );
  onRoute(
    "GET",
    MISSING,
    missingPage({
      cards: [missingCard({ providerSceneId: FIRST_SCENE })],
      catalogueSize: 1,
      instanceCatalogueCount: 340,
      providerCatalogueCount: 1205,
    }),
  );
  onRoute("POST", `${MISSING}/monitor-all`, { jobId: null, refusal: "noInstanceConnected" });
  const { result } = await mounted();
  await waitFor(() => {
    expect(result.current.state.entity?.scope).toBe("allScenes");
  });

  act(() => {
    result.current.markAll("monitor");
  });
  await waitFor(() => {
    expect(result.current.state.bulk.kind).toBe("refused");
  });
  const reads = callsTo("GET", MISSING).length;
  await act(() => vi.advanceTimersByTimeAsync(30_000));

  expect(callsTo("GET", MISSING)).toHaveLength(reads);
  expect(result.current.state.bulk.kind).toBe("refused");
});

// Monitoring the studio from the header asks Whisparr for its scenes. A reading that failed carries
// null, and nobody asked for anything.
test.each<[string, Sent<EntityMonitoringView>, boolean]>([
  [
    "once Whisparr reads in the studio's scenes",
    monitoringView({ monitored: true, readsCatalogue: true }),
    true,
  ],
  ["not where that reading failed", monitoringRefused("didNotReachWhisparr"), false],
])("follows the scenes Whisparr adds %s", async (_, answered, adding) => {
  onRoute("GET", "entity/studio/42/monitoring", monitoringView({ readsCatalogue: false }));
  answerSetupReadAgain();
  const { result } = await mounted();
  await waitFor(() => {
    expect(result.current.state.entity?.readsCatalogue).toBe(false);
  });

  onRoute("GET", "entity/studio/42/monitoring", answered);
  act(() => {
    result.current.refresh();
  });

  await waitFor(() => {
    expect(result.current.state.entity?.readsCatalogue).toBe(answered.readsCatalogue);
  });
  expect(result.current.state.arrival?.adding).toBe(adding);
});

test("reads the list by itself once the studio was added in Whisparr", async () => {
  onRoute("GET", MISSING, missingPage({ refusal: "entityNotInWhisparr" }));
  onRoute("GET", "entity/studio/42/monitoring", monitoringView({ present: false }));
  const client = createTestQueryClient();
  const { result } = renderHook(
    () => useMissing("studio", 42, { q: "", page: 1, perPage: 40, sort: null, filters: {} }),
    { wrapper: ({ children }) => withQueryClient(children, client) },
  );
  await waitFor(() => {
    expect(result.current.state.entity).toBeDefined();
    expect(result.current.state.view?.refusal).toBe("entityNotInWhisparr");
  });

  onRoute("GET", MISSING, pageAnswer(FIRST_SCENE));
  onRoute("GET", "entity/studio/42/monitoring", monitoringView({ readsCatalogue: false }));
  await act(() =>
    client.refetchQueries({
      predicate: ({ queryKey }) => JSON.stringify(queryKey).includes("onitoring"),
    }),
  );

  await waitFor(() => {
    expect(result.current.state.view?.cards).toHaveLength(1);
  });
  expect(callsTo("GET", MISSING).at(-1)?.query.get("fresh")).toBe("true");
});

// The server holds the instance's list so that a page turn costs no read of Whisparr. Only the
// reads the interval makes while scenes arrive ask Whisparr again.
test("once the count stops moving, a page turn reads the held list", async () => {
  vi.useFakeTimers({ shouldAdvanceTime: true });
  onRoute(
    "GET",
    "entity/studio/42/monitoring",
    monitoringView({ monitored: true, scope: "allScenes", readsCatalogue: true }),
  );
  onRoute(
    "GET",
    MISSING,
    missingPage({
      cards: [missingCard({ providerSceneId: FIRST_SCENE })],
      catalogueSize: 1,
      instanceCatalogueCount: 1204,
      providerCatalogueCount: 1205,
    }),
  );
  const hook = await mounted();
  await waitFor(() => {
    expect(hook.result.current.state.entity?.scope).toBe("allScenes");
  });
  for (let read = 0; read < 9; read++) await act(() => vi.advanceTimersByTimeAsync(15_000));
  expect(hook.result.current.state.arrival?.settled).toBe(true);

  hook.rerender({ coveId: 42, page: 2 });

  await waitFor(() => {
    expect(callsTo("GET", MISSING).at(-1)?.query.get("page")).toBe("2");
  });
  expect(callsTo("GET", MISSING).at(-1)?.query.get("fresh")).toBeNull();
});

// The control on the case above: a press that named a job is still waiting, so a state left at
// rest there would not tell a wiped refusal from an unstarted run.
test("a monitor-all that named a job is waiting rather than refused", async () => {
  const { result } = await mounted();

  act(() => {
    result.current.markAll("monitor");
  });

  await waitFor(() => {
    expect(result.current.state.bulk).toEqual({ kind: "started", jobId: "job-1" });
  });
});

test("unmonitoring the whole list asks its own route and sends no scene", async () => {
  const { result } = await mounted();

  act(() => {
    result.current.markAll("unmonitor");
  });

  await waitFor(() => {
    expect(posted()).toHaveLength(1);
  });
  expect(posted()[0].route).toBe("entity/studio/42/missing/unmonitor-all");
  expect(posted()[0].body).toBeUndefined();
});

// A read in flight over content keeps the content, so the grid never blanks between pages.
test("keeps the previous page on screen while the next one is read", async () => {
  const second = Promise.withResolvers<Sent<MissingPageView>>();
  onRoute("GET", MISSING, (call) =>
    call.query.get("page") === "2" ? second.promise : pageAnswer(FIRST_SCENE),
  );
  const hook = await mounted();

  hook.rerender({ coveId: 42, page: 2 });

  await waitFor(() => {
    expect(callsTo("GET", MISSING).map((call) => call.query.get("page"))).toEqual(["1", "2"]);
  });
  expect(hook.result.current.state.view?.cards[0].providerSceneId).toBe(FIRST_SCENE);
  expect(hook.result.current.state.read).toEqual({
    reading: true,
    failed: false,
    hasContent: true,
  });

  act(() => {
    second.resolve(pageAnswer(SECOND_SCENE));
  });
  await waitFor(() => {
    expect(hook.result.current.state.view?.cards[0].providerSceneId).toBe(SECOND_SCENE);
  });
});

test("does not keep another entity's page on screen while this one is read", async () => {
  onRoute("GET", "entity/studio/43/missing", neverAnswers);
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
  onRoute("GET", MISSING, pageAnswer(FIRST_SCENE));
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
      goneQualityProfile: null,
      libraryPath: null,
      failed: false,
      search: null,
    });
  });
});

// The server has dropped its held copy, so the read shows the list as Whisparr now holds it.
test("a search that found no entry reads the page again", async () => {
  onRoute("GET", MISSING, pageAnswer(FIRST_SCENE));
  onRoute("POST", `${MISSING}/${FIRST_SCENE}/search`, {
    state: "notAdded",
    refusal: "whisparrHasNoEntryForScene",
    searchIsWithWhisparr: false,
    goneQualityProfile: null,
    libraryPath: null,
  });
  const { result } = await mounted();

  act(() => {
    result.current.pressCard("search", FIRST_SCENE);
  });

  await waitFor(() => {
    expect(callsTo("GET", MISSING)).toHaveLength(2);
  });
});

test("a Refresh whose fresh read fails asks Whisparr again on the retry", async () => {
  let reads = 0;
  onRoute("GET", MISSING, () => {
    reads += 1;
    return reads === 2 ? errorAnswer(503) : pageAnswer();
  });
  const hook = await mounted();

  act(() => {
    hook.result.current.refresh();
  });
  await waitFor(() => {
    expect(callsTo("GET", MISSING)).toHaveLength(3);
  });
  expect(callsTo("GET", MISSING).map((call) => call.query.get("fresh"))).toEqual([
    null,
    "true",
    "true",
  ]);

  hook.rerender({ coveId: 42, page: 2 });
  await waitFor(() => {
    expect(callsTo("GET", MISSING)).toHaveLength(4);
  });
  expect(callsTo("GET", MISSING)[3].query.get("fresh")).toBeNull();
});

// Reading again needs the same permission, so a retry would be refused too and only delay the
// sentence that says why.
test("a page read Cove refuses for want of a permission is sent once", async () => {
  onRoute("GET", MISSING, errorAnswer(403, permissionDenial("videos.read")));
  // Cove's client retries every failed read once unless the query says otherwise.
  const client = createTestQueryClient();
  client.setDefaultOptions({ queries: { retry: 1, retryDelay: 0, staleTime: 30_000 } });
  const hook = renderHook(
    () => useMissing("studio", 42, { q: "", page: 1, perPage: 40, sort: null, filters: {} }),
    { wrapper: ({ children }) => withQueryClient(children, client) },
  );

  await waitFor(() => {
    expect(hook.result.current.state.readRefused).toBe(true);
  });
  expect(callsTo("GET", MISSING)).toHaveLength(1);
});
