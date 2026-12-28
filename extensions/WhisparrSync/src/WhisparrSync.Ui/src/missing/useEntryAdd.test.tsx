// @vitest-environment jsdom
import { afterEach, expect, test, vi } from "vitest";
import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { withQueryClient } from "@cove-extensions/ui-shared/testQueryClient";

import { callsTo, errorAnswer, onRoute } from "../common/lib/testHost";
import { createSetupQueryClient } from "../common/lib/testSetup";
import {
  FULL_ACCESS,
  jobStatus,
  missingPage,
  monitoringView,
  permissionDenial,
  refusal,
  SETUP_READY,
  setupFailing,
  setupIncomplete,
  trackResult,
} from "../common/lib/testAnswers";
import {
  type EntityMonitoringView,
  type MissingTrackResult,
  type RefusalKind,
  type SetupCheckView,
} from "../wire";
import { WhisparrPerformerMissingTab } from "./MissingTab";
import {
  addProgress,
  addWithoutMonitoring,
  advance,
  CARD,
  fakeClock,
  listPage,
  MISSING,
  studioNotAsked,
  tabOver,
} from "./testMissingTab";

vi.mock("@cove/runtime/components", () => import("./testCoveList"));

afterEach(() => window.history.replaceState({}, "", "/"));

test("offers to add the rest of a studio's scenes, then follows the list as it grows", async () => {
  fakeClock();
  const listing = (instanceCatalogueCount: number) =>
    missingPage({ instanceCatalogueCount, providerCatalogueCount: 1231 });
  tabOver(listing(2));
  const whisparr = studioNotAsked();
  onRoute("POST", `${MISSING}/track`, (): MissingTrackResult => {
    whisparr.asked = true;
    return trackResult();
  });

  const notice = await screen.findByRole("region", { name: "This list is incomplete" });
  expect(
    within(notice).getByText(
      "Whisparr has 2 of about 1,231 scenes for this studio. Add them all to see what you are missing.",
    ),
  ).toBeDefined();
  expect(within(notice).getByText("This does not monitor or download anything.")).toBeDefined();
  expect(listPage()).toBeNull();
  await advance(180_000);

  fireEvent.click(screen.getByRole("button", { name: "Add all scenes to Whisparr" }));

  expect(await screen.findByText(addProgress("2", "1,231"))).toBeDefined();
  expect(screen.getByRole("region", { name: "Whisparr is adding scenes" })).toBeDefined();
  expect(screen.queryByRole("button", { name: "Add all scenes to Whisparr" })).toBeNull();
  expect(callsTo("POST", `${MISSING}/track`)[0].body).toEqual({ mode: "trackOnly" });
  onRoute("GET", MISSING, listing(600));
  await advance(15_000);
  expect(await screen.findByText(addProgress("600", "1,231"))).toBeDefined();
});

test("a studio added from the tab reads at once as one Whisparr is adding the scenes of", async () => {
  const user = userEvent.setup();
  let added = false;
  tabOver(missingPage({ refusal: "entityNotInWhisparr" }));
  onRoute("GET", "entity/studio/7/monitoring", () =>
    monitoringView({ present: added, readsCatalogue: added ? true : null }),
  );
  onRoute("POST", `${MISSING}/track`, (): MissingTrackResult => {
    added = true;
    onRoute("GET", MISSING, missingPage({ providerCatalogueCount: 154 }));
    return trackResult();
  });

  await addWithoutMonitoring(user);

  expect(await screen.findByText(addProgress("0", "154"))).toBeDefined();
});

// Pressable any sooner, the control would add a studio that Whisparr already has.
test("the add control waits until the studio is read again after the add", async () => {
  const user = userEvent.setup();
  const again = Promise.withResolvers<EntityMonitoringView>();
  tabOver(missingPage({ refusal: "entityNotInWhisparr" }));
  onRoute("POST", `${MISSING}/track`, NOT_REACHED);

  await user.click(await screen.findByRole("button", { name: "Add to Whisparr…" }));
  onRoute("GET", "entity/studio/7/monitoring", () => again.promise);
  await user.click(await screen.findByRole("menuitem", { name: /^Add without monitoring/ }));
  await waitFor(() => expect(callsTo("GET", "entity/studio/7/monitoring")).toHaveLength(2));
  expect(screen.queryByRole("button", { name: "Add to Whisparr…" })).toBeNull();

  again.resolve(monitoringView({ present: false }));
  expect(await screen.findByRole("button", { name: "Add to Whisparr…" })).toBeDefined();
});

test("an incomplete list keeps its cards and its toolbar under the notice", async () => {
  tabOver(
    missingPage({
      cards: [CARD],
      catalogueSize: 1,
      instanceCatalogueCount: 2,
      providerCatalogueCount: null,
    }),
  );
  studioNotAsked();

  const notice = await screen.findByRole("region", { name: "This list can be incomplete" });
  expect(
    within(notice).getByText(
      "Whisparr is not set to add every scene for this studio. Add them all to see what you are missing.",
    ),
  ).toBeDefined();
  expect(screen.getByText(CARD.title)).toBeDefined();
  expect(listPage()).not.toBeNull();
});

test("an account that cannot change Whisparr is told the list is incomplete and offered no control", async () => {
  tabOver(
    missingPage({ instanceCatalogueCount: 2, providerCatalogueCount: 154 }),
    "allScenes",
    "/studios/7",
    SETUP_READY,
    { canChangeWhisparr: false, canOpenSettings: false },
  );
  studioNotAsked();

  expect(
    await screen.findByText("Whisparr has 2 of about 154 scenes for this studio."),
  ).toBeDefined();
  expect(screen.queryAllByRole("button")).toEqual([]);
});

test.each<[RefusalKind, string]>([
  [
    "severalIdentitiesInThisNamespace",
    'This studio has more than one StashDB ID. Remove the wrong ones under "Remote IDs" in the studio\'s Edit dialog.',
  ],
  [
    "instanceRefused",
    "Whisparr refused the change. The reason is in Whisparr's System → Log Files.",
  ],
])("an add refused for %s says why", async (kind, sentence) => {
  const user = userEvent.setup();
  tabOver(missingPage({ refusal: "entityNotInWhisparr", providerName: "StashDB" }));
  onRoute("GET", "entity/studio/7/monitoring", monitoringView({ source: "stashDb" }));
  onRoute("POST", `${MISSING}/track`, trackResult({ outcome: "notAdded", refusal: refusal(kind) }));

  await addWithoutMonitoring(user);

  expect(
    await screen.findByText(
      (_, element) =>
        element?.getAttribute("role") === "status" && element.textContent === sentence,
    ),
  ).toBeDefined();
});

test("an add refused because the chosen quality profile is gone names that profile", async () => {
  const user = userEvent.setup();
  tabOver(missingPage({ refusal: "entityNotInWhisparr" }));
  onRoute(
    "POST",
    `${MISSING}/track`,
    trackResult({
      outcome: "notAdded",
      refusal: refusal("chosenQualityProfileGone", { goneQualityProfile: "Any 1080p" }),
    }),
  );

  await addWithoutMonitoring(user);

  const link = await screen.findByRole("link", { name: "Settings → Extensions → Whisparr Sync" });
  expect(link.parentElement?.textContent).toBe(
    "Any 1080p is no longer in Whisparr. Choose another quality profile in Settings → Extensions → Whisparr Sync.",
  );
});

test("a refused add names the page's source, and opening the panel again clears it", async () => {
  const user = userEvent.setup();
  tabOver(missingPage({ refusal: "entityNotInWhisparr", providerName: "StashDB" }));
  onRoute(
    "POST",
    `${MISSING}/track`,
    trackResult({ outcome: "notAdded", refusal: refusal("noIdentityInThisNamespace") }),
  );
  const stated =
    'Cove has no StashDB ID for this studio. Add it under "Remote IDs" in its Edit dialog.';

  await addWithoutMonitoring(user);
  expect(await screen.findByText(stated)).toBeDefined();

  await user.click(screen.getByRole("button", { name: "Add to Whisparr…" }));

  expect(screen.getByRole("menuitem", { name: /^Add without monitoring/ })).toBeDefined();
  expect(screen.queryByText(stated)).toBeNull();
});

const NOT_REACHED = trackResult({ outcome: "notAdded", refusal: refusal("didNotReachWhisparr") });

// The add can reach Whisparr and its answer not come back, so nobody knows what was changed.
test.each([
  ["whose answer was lost", errorAnswer(500)],
  ["that did not get through to Whisparr", NOT_REACHED],
])("an add %s says it did not finish, and reads the tab again", async (_, answer) => {
  const user = userEvent.setup();
  tabOver(missingPage({ refusal: "entityNotInWhisparr" }));
  onRoute("POST", `${MISSING}/track`, answer);

  await user.click(await screen.findByRole("button", { name: "Add to Whisparr…" }));
  const reads = callsTo("GET", MISSING).length;
  await user.click(await screen.findByRole("menuitem", { name: /^Add without monitoring/ }));

  expect(await screen.findByText("Cove could not finish the change. Try again.")).toBeDefined();
  expect(callsTo("GET", MISSING)).toHaveLength(reads + 1);
  expect(callsTo("GET", "entity/studio/7/monitoring")).toHaveLength(2);
});

test.each<[string, MissingTrackResult | ReturnType<typeof errorAnswer>, string]>([
  [
    "a change Cove could not confirm",
    trackResult({ outcome: "notConfirmed", refusal: refusal("instanceDidNotReportTheChange") }),
    "Whisparr accepted the change, but Cove could not confirm it. Reload the page.",
  ],
  [
    "a press Cove refused for a reason that is gone once it is read again",
    errorAnswer(403, permissionDenial("extensions.configure")),
    "Cove could not finish the change. Try again.",
  ],
])("the notice over an incomplete list states %s", async (_, answer, sentence) => {
  tabOver(missingPage({ instanceCatalogueCount: 2, providerCatalogueCount: 154 }));
  studioNotAsked();
  onRoute("POST", `${MISSING}/track`, answer);
  onRoute("GET", "access", FULL_ACCESS);

  await userEvent
    .setup()
    .click(await screen.findByRole("button", { name: "Add all scenes to Whisparr" }));

  expect(await screen.findByText(sentence)).toBeDefined();
  expect(screen.getByRole("button", { name: "Add all scenes to Whisparr" })).toBeDefined();
});

test("an add sends the way the person confirmed", async () => {
  const user = userEvent.setup();
  tabOver(missingPage({ refusal: "entityNotInWhisparr" }));
  onRoute("POST", `${MISSING}/track`, trackResult());

  await user.click(await screen.findByRole("button", { name: "Add to Whisparr…" }));
  await user.click(await screen.findByRole("menuitem", { name: /^Monitor new releases/ }));
  await user.click(
    within(screen.getByRole("dialog")).getByRole("button", { name: "Monitor new releases" }),
  );

  await waitFor(() =>
    expect(callsTo("POST", `${MISSING}/track`).map((call) => call.body)).toEqual([
      { mode: "monitorNewReleases" },
    ]),
  );
});

const NEVER_FINISHED = "Monitor new releases did not finish. The job was cancelled.";

// The add takes at once, and the job behind it can end hours later, also while the tab is closed.
test("the tab says while the new releases of a performer are not monitored yet, and why they never were", async () => {
  const user = userEvent.setup();
  const track = "entity/performer/7/missing/track";
  const monitoring = "entity/performer/7/monitoring";
  onRoute("GET", "entity/performer/7/missing", missingPage({ refusal: "entityNotInWhisparr" }));
  onRoute("GET", monitoring, monitoringView({ kind: "performer", present: false }));
  onRoute("POST", track, trackResult({ jobId: "job-1" }));
  onRoute("GET", "job-status/job-1", jobStatus("running"));
  fakeClock();
  const client = createSetupQueryClient(SETUP_READY, FULL_ACCESS);
  const open = () =>
    render(withQueryClient(<WhisparrPerformerMissingTab entityId={7} />, client)).unmount;
  const close = open();

  await user.click(await screen.findByRole("button", { name: "Add to Whisparr…" }));
  await user.click(await screen.findByRole("menuitem", { name: /^Monitor new releases/ }));
  await user.click(
    within(screen.getByRole("dialog")).getByRole("button", { name: "Monitor new releases" }),
  );
  expect(
    await screen.findByText(/^Whisparr reads the scenes of this performer first/),
  ).toBeDefined();

  close();
  open();
  expect(
    await screen.findByText(/^Whisparr reads the scenes of this performer first/),
  ).toBeDefined();

  const reads = callsTo("GET", monitoring).length;
  onRoute("GET", "job-status/job-1", jobStatus("cancelled", { summary: NEVER_FINISHED }));
  await advance(10_000);

  expect(await screen.findByText(NEVER_FINISHED)).toBeDefined();
  expect(callsTo("GET", monitoring).length).toBeGreaterThan(reads);
});

// The setup was ready when the tab read it, and a check failed before the press reached the server.
test("an add refused for the setup waits until it is read again, then only the tab's note says why", async () => {
  const setup = Promise.withResolvers<SetupCheckView>();
  tabOver(missingPage({ instanceCatalogueCount: 2, providerCatalogueCount: 154 }));
  studioNotAsked();
  onRoute("GET", "setup", () => setup.promise);
  onRoute("POST", `${MISSING}/track`, errorAnswer(409, setupIncomplete("File renaming")));

  await userEvent
    .setup()
    .click(await screen.findByRole("button", { name: "Add all scenes to Whisparr" }));
  await waitFor(() => expect(callsTo("GET", "setup")).toHaveLength(1));
  expect(screen.getByRole("button", { name: /^Adding…/ })).toBeDefined();

  setup.resolve(setupFailing({ kind: "renaming", reason: "renameFoldersOn" }));
  expect((await screen.findByRole("note")).textContent).toContain("File renaming check failed");
  const notice = await screen.findByRole("region", { name: "This list is incomplete" });
  await within(notice).findByRole("button", { name: /^Add all scenes to Whisparr/ });
  expect(within(notice).getAllByRole("status").at(-1)?.textContent).toBe("");
});

test("an add Cove could not confirm has the list follow the scenes that arrive", async () => {
  const user = userEvent.setup();
  tabOver(missingPage({ refusal: "entityNotInWhisparr" }));
  onRoute("POST", `${MISSING}/track`, (): MissingTrackResult => {
    onRoute("GET", MISSING, missingPage({ providerCatalogueCount: 154 }));
    return trackResult({
      outcome: "notConfirmed",
      refusal: refusal("instanceDidNotReportTheChange"),
    });
  });

  await addWithoutMonitoring(user);

  expect(await screen.findByText(addProgress("0", "154"))).toBeDefined();
});
