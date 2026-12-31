// @vitest-environment jsdom
import { afterEach, expect, test, vi } from "vitest";
import { act, fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { callsTo, errorAnswer, hostCalls, onRoute } from "../common/lib/testHost";
import {
  jobStatus,
  missingActionResult,
  missingPage,
  monitoringRefused,
  monitoringView,
  SETUP_READY,
  setupFailing,
} from "../common/lib/testAnswers";
import { withQueryClient } from "@cove-extensions/ui-shared/testQueryClient";
import { answerSetupReadAgain, createSetupQueryClient } from "../common/lib/testSetup";
import { whisparrSyncGetMonitoringQueryKey, type EntityMonitoringView } from "../wire";
import {
  addProgress,
  advance,
  canStillGrow,
  CARD,
  fakeClock,
  lastRead,
  MISSING,
  monitorTheSelection,
  selectionBar,
  studioNotAsked,
  tabOver,
} from "./testMissingTab";
import { WhisparrPerformerMissingTab, WhisparrStudioMissingTab } from "./MissingTab";

vi.mock("@cove/runtime/components", () => import("./testCoveList"));

afterEach(() => window.history.replaceState({}, "", "/"));

// The server holds Whisparr's list between page reads.
test("Refresh reads the instance's list again, and the first read takes the held one", async () => {
  const arriving = {
    cards: [CARD],
    catalogueSize: 12,
    providerCatalogueCount: 1205,
  };
  tabOver(missingPage({ ...arriving, instanceCatalogueCount: 340 }));
  onRoute("GET", MISSING, (call) =>
    missingPage({
      ...arriving,
      instanceCatalogueCount: call.query.get("fresh") === "true" ? 600 : 340,
    }),
  );

  expect(await screen.findByText(canStillGrow("340", "1,205"))).toBeDefined();
  await userEvent.setup().click(screen.getByRole("button", { name: "Refresh" }));

  expect(await screen.findByText(addProgress("600", "1,205"))).toBeDefined();
});

// The server answers every read from a held setup reading that found Whisparr unreachable, so the
// setup is read again before the list.
test("Refresh reads the setup again, then the list and the entity's monitoring", async () => {
  tabOver(missingPage(), "/studios/7", setupFailing({ kind: "connection", reason: "unreachable" }));
  answerSetupReadAgain(SETUP_READY);
  await waitFor(() => expect(callsTo("GET", "entity/studio/7/monitoring")).toHaveLength(1));
  expect((await screen.findByRole("note")).textContent).toBe(
    "Cove could not reach Whisparr. Check that Whisparr is running. These are the last values Cove read. Select Refresh to try again.",
  );
  const before = hostCalls.length;

  await userEvent.setup().click(screen.getByRole("button", { name: "Refresh" }));

  await waitFor(() => expect(screen.queryByRole("note")).toBeNull());
  await waitFor(() => expect(callsTo("GET", "entity/studio/7/monitoring")).toHaveLength(2));
  expect(
    hostCalls
      .slice(before)
      .map((call) => `${call.method} ${call.route}`)
      .sort(),
  ).toEqual([
    "GET entity/studio/7/missing",
    "GET entity/studio/7/monitoring",
    "POST setup/read-again",
  ]);
  expect(hostCalls[before]?.route).toBe("setup/read-again");
});

const ARRIVING = {
  cards: [CARD],
  catalogueSize: 12,
  providerCatalogueCount: 1205,
};

test("reads the list again on its own, from the instance, while Whisparr is still adding scenes", async () => {
  fakeClock();
  tabOver(missingPage({ ...ARRIVING, instanceCatalogueCount: 340 }));
  onRoute("GET", MISSING, (call) =>
    missingPage({
      ...ARRIVING,
      instanceCatalogueCount: call.query.get("fresh") === "true" ? 600 : 340,
    }),
  );
  expect(await screen.findByText(canStillGrow("340", "1,205"))).toBeDefined();

  await advance(15_000);

  expect(await screen.findByText(addProgress("600", "1,205"))).toBeDefined();
});

// One exclusion keeps Whisparr's list short of the source's count for good.
test("stops reading once the count stops moving, and says excluded scenes are not added", async () => {
  fakeClock();
  tabOver(missingPage({ ...ARRIVING, instanceCatalogueCount: 1204 }));
  expect(await screen.findByText(canStillGrow("1,204", "1,205"))).toBeDefined();

  for (let read = 0; read < 8; read++) await advance(15_000);

  expect(
    await screen.findByText(
      "Whisparr has 1,204 of about 1,205 scenes for this studio. It does not add scenes that are on its Import List Exclusions.",
    ),
  ).toBeDefined();
  const reads = callsTo("GET", MISSING).length;
  await advance(60_000);
  expect(callsTo("GET", MISSING)).toHaveLength(reads);
});

const MONITORED = { ...CARD, state: "monitored" as const };

test("a card whose release waits out a delay shows the download soon after its start", async () => {
  fakeClock();
  const pending = {
    stage: "pending" as const,
    percent: null,
    reason: null,
    canBeRemoved: false,
    needsADecision: false,
  };
  tabOver(missingPage({ cards: [{ ...MONITORED, downloads: [pending] }], catalogueSize: 1 }));
  const card = await screen.findByRole("article");
  for (let read = 0; read < 3; read++) await advance(60_000);
  // Slower than a download that moves, because a delay can take days.
  expect(callsTo("GET", MISSING)).toHaveLength(4);

  // The release no longer waits, and its download is not in Whisparr's queue yet.
  onRoute("GET", MISSING, missingPage({ cards: [MONITORED], catalogueSize: 1 }));
  await advance(60_000);
  expect(callsTo("GET", MISSING)).toHaveLength(5);

  const download = {
    stage: "downloading" as const,
    percent: 5,
    reason: null,
    canBeRemoved: false,
    needsADecision: false,
  };
  onRoute(
    "GET",
    MISSING,
    missingPage({ cards: [{ ...MONITORED, downloads: [download] }], catalogueSize: 1 }),
  );
  await advance(15_000);

  expect(await within(card).findByText("Downloading 5%")).toBeDefined();
});

test("after a search the card follows its download until the scene is imported, then the reads stop", async () => {
  fakeClock();
  tabOver(missingPage({ cards: [MONITORED], catalogueSize: 1 }));
  onRoute("POST", `${MISSING}/${CARD.providerSceneId}/search`, missingActionResult());
  const card = await screen.findByRole("article");
  await advance(60_000);
  expect(callsTo("GET", MISSING)).toHaveLength(1);

  fireEvent.click(within(card).getByRole("button", { name: /^Search / }));
  await waitFor(() => expect(callsTo("GET", MISSING)).toHaveLength(2));
  const download = {
    stage: "downloading" as const,
    percent: 45,
    reason: null,
    canBeRemoved: false,
    needsADecision: false,
  };
  onRoute(
    "GET",
    MISSING,
    missingPage({ cards: [{ ...MONITORED, downloads: [download] }], catalogueSize: 1 }),
  );
  await advance(15_000);
  expect(await within(card).findByText("Downloading 45%")).toBeDefined();
  // The held copy of Whisparr's list is enough.
  expect(callsTo("GET", MISSING).at(-1)?.query.get("fresh")).toBeNull();

  // Longer than the tab waits for a search.
  for (let read = 0; read < 10; read++) await advance(15_000);
  onRoute("GET", MISSING, missingPage());
  await advance(15_000);
  await waitFor(() => expect(screen.queryByRole("article")).toBeNull());

  for (let read = 0; read < 8; read++) await advance(15_000);
  const reads = callsTo("GET", MISSING).length;
  await advance(60_000);
  expect(callsTo("GET", MISSING)).toHaveLength(reads);
});

test("a selection's search is followed too, and nothing is read while the page is hidden", async () => {
  fakeClock();
  const user = userEvent.setup();
  tabOver(missingPage({ cards: [MONITORED], catalogueSize: 1 }));
  onRoute("POST", `${MISSING}/bulk-monitor`, { jobId: "job-1" });
  onRoute("GET", "/api/jobs/job-1", jobStatus("completed"));
  await user.click(await screen.findByRole("button", { name: `Select ${CARD.title}` }));
  await user.click(within(selectionBar()).getByRole("button", { name: "Search" }));
  await user.click(within(screen.getByRole("dialog")).getByRole("button", { name: "Search" }));
  await waitFor(() => expect(callsTo("GET", MISSING)).toHaveLength(2));

  await advance(15_000);
  expect(callsTo("GET", MISSING)).toHaveLength(3);

  const visibility = vi.spyOn(document, "visibilityState", "get").mockReturnValue("hidden");
  await advance(60_000);
  expect(callsTo("GET", MISSING)).toHaveLength(3);
  visibility.mockRestore();
});

test("a Refresh that fails keeps the cards on screen and says they are the last ones read", async () => {
  const onePage = missingPage({
    cards: [CARD],
    catalogueSize: 1,
  });
  tabOver(onePage);
  onRoute("GET", MISSING, (call) =>
    call.query.get("fresh") === "true" ? errorAnswer(500) : onePage,
  );

  expect(await screen.findByText(CARD.title)).toBeDefined();
  await userEvent.setup().click(screen.getByRole("button", { name: "Refresh" }));

  expect(
    await screen.findByText(
      "Cove could not read this again. These are the last values it read. Select Refresh to try again.",
    ),
  ).toBeDefined();
  expect(screen.getByText(CARD.title)).toBeDefined();
});

test("the tab of a performer's page reads that performer's list", async () => {
  onRoute("GET", "entity/performer/7/missing", missingPage({ cards: [CARD], catalogueSize: 1 }));
  onRoute("GET", "entity/performer/7/monitoring", monitoringView({ monitored: true }));
  render(
    withQueryClient(
      <WhisparrPerformerMissingTab entityId={7} />,
      createSetupQueryClient(SETUP_READY),
    ),
  );

  expect(await screen.findByText(CARD.title)).toBeDefined();
});

// A page that lands takes away why the run did not start, which the user may not have read yet.
test("why a run did not start stays while Whisparr is still adding scenes", async () => {
  fakeClock();
  const user = userEvent.setup();
  tabOver(missingPage({ ...ARRIVING, instanceCatalogueCount: 340, providerName: "a source" }));
  onRoute("POST", `${MISSING}/bulk-monitor`, errorAnswer(404));
  await monitorTheSelection(user);
  const reason = "Cove could not start the job. Try again.";
  await within(selectionBar()).findByText(reason);
  const reads = callsTo("GET", MISSING).length;

  await advance(30_000);

  expect(callsTo("GET", MISSING)).toHaveLength(reads);
  expect(within(selectionBar()).getByText(reason)).toBeDefined();
});

// Monitoring the studio from the page's header asks Whisparr for its scenes. A failed reading says
// neither.
test.each<[string, EntityMonitoringView, string[]]>([
  [
    "follows the scenes once Whisparr reads them in",
    monitoringView({ monitored: true, readsCatalogue: true }),
    ["Whisparr is adding scenes"],
  ],
  ["follows nothing where that reading failed", monitoringRefused("didNotReachWhisparr"), []],
])("%s", async (_, answered, headings) => {
  tabOver(missingPage({ cards: [CARD], instanceCatalogueCount: 2, providerCatalogueCount: 154 }));
  studioNotAsked();
  answerSetupReadAgain();
  await screen.findByRole("region", { name: "This list is incomplete" });

  onRoute("GET", "entity/studio/7/monitoring", answered);
  await userEvent.setup().click(screen.getByRole("button", { name: "Refresh" }));

  await waitFor(() =>
    expect(screen.queryByRole("region", { name: "This list is incomplete" })).toBeNull(),
  );
  expect(screen.queryAllByRole("heading", { level: 2 }).map((one) => one.textContent)).toEqual(
    headings,
  );
});

test("the list is read by itself once the studio was added in Whisparr", async () => {
  onRoute("GET", "entity/studio/7/monitoring", monitoringView({ present: false }));
  onRoute("GET", MISSING, missingPage({ refusal: "entityNotInWhisparr" }));
  const client = createSetupQueryClient();
  render(withQueryClient(<WhisparrStudioMissingTab entityId={7} />, client));
  await screen.findByRole("button", { name: "Add to Whisparr…" });

  onRoute("GET", MISSING, missingPage({ cards: [CARD], catalogueSize: 1 }));
  onRoute("GET", "entity/studio/7/monitoring", monitoringView({ readsCatalogue: false }));
  await act(() =>
    client.refetchQueries({
      queryKey: whisparrSyncGetMonitoringQueryKey({ path: { kind: "studio", coveId: 7 } }),
    }),
  );

  expect(await screen.findByText(CARD.title)).toBeDefined();
  expect(callsTo("GET", MISSING).at(-1)?.query.get("fresh")).toBe("true");
});

test("once the count stops moving, a page turn reads the held list", async () => {
  fakeClock();
  tabOver(missingPage({ ...ARRIVING, catalogueSize: 80, instanceCatalogueCount: 1204 }));
  await screen.findByText(canStillGrow("1,204", "1,205"));
  for (let read = 0; read < 9; read++) await advance(15_000);
  expect(callsTo("GET", MISSING).at(-1)?.query.get("fresh")).toBe("true");

  fireEvent.click(screen.getByRole("button", { name: "Next page" }));

  await waitFor(() => expect(lastRead()).toBe("page=2&perPage=40"));
});

test("a Refresh whose read of Whisparr fails asks Whisparr again on the retry", async () => {
  const user = userEvent.setup();
  let reads = 0;
  tabOver(missingPage());
  answerSetupReadAgain();
  onRoute("GET", MISSING, () => {
    reads += 1;
    return reads === 2 ? errorAnswer(503) : missingPage({ cards: [CARD], catalogueSize: 80 });
  });
  await screen.findByText(CARD.title);

  await user.click(screen.getByRole("button", { name: "Refresh" }));
  await waitFor(() => expect(callsTo("GET", MISSING)).toHaveLength(3));
  await user.click(await screen.findByRole("button", { name: "Next page" }));
  await waitFor(() => expect(callsTo("GET", MISSING)).toHaveLength(4));

  expect(callsTo("GET", MISSING).map((call) => call.query.get("fresh"))).toEqual([
    null,
    "true",
    "true",
    null,
  ]);
});

// A page that lands takes away why a run did not start.
test("the window getting focus reads the entity again and leaves the list as it is", async () => {
  tabOver(missingPage({ cards: [CARD], catalogueSize: 1 })).client.setDefaultOptions({
    queries: { staleTime: 0 },
  });
  await screen.findByText(CARD.title);
  const monitoringReads = callsTo("GET", "entity/studio/7/monitoring").length;

  act(() => {
    window.dispatchEvent(new Event("visibilitychange"));
  });

  await waitFor(() =>
    expect(callsTo("GET", "entity/studio/7/monitoring")).toHaveLength(monitoringReads + 1),
  );
  expect(callsTo("GET", MISSING)).toHaveLength(1);
});

test("the list is not read by itself while a run is under way", async () => {
  fakeClock();
  tabOver(missingPage({ ...ARRIVING, instanceCatalogueCount: 340 }));
  onRoute("POST", `${MISSING}/bulk-monitor`, { jobId: "job-1" });
  onRoute("GET", "/api/jobs/job-1", jobStatus("running"));
  await monitorTheSelection(userEvent.setup());
  await waitFor(() => expect(callsTo("GET", "/api/jobs/job-1")).toHaveLength(1));
  const reads = callsTo("GET", MISSING).length;

  await advance(30_000);

  expect(callsTo("GET", MISSING)).toHaveLength(reads);
});

// Whisparr had been asked for the scenes long before, so its count need not be rising.
test("a studio first read while Whisparr was down is not taken for one just asked for", async () => {
  tabOver(missingPage({ ...ARRIVING, instanceCatalogueCount: 340 }));
  onRoute("GET", "entity/studio/7/monitoring", monitoringRefused("didNotReachWhisparr"));
  answerSetupReadAgain();
  await screen.findByText(CARD.title);
  await waitFor(() => expect(callsTo("GET", "entity/studio/7/monitoring")).toHaveLength(1));

  onRoute("GET", "entity/studio/7/monitoring", monitoringView({ readsCatalogue: true }));
  await userEvent.setup().click(screen.getByRole("button", { name: "Refresh" }));
  await waitFor(() => expect(callsTo("GET", "entity/studio/7/monitoring")).toHaveLength(2));

  expect(await screen.findByText(canStillGrow("340", "1,205"))).toBeDefined();
  expect(screen.queryByText(addProgress("340", "1,205"))).toBeNull();
});
