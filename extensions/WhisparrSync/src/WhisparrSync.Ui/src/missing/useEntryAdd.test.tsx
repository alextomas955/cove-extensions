// @vitest-environment jsdom
import { afterEach, beforeEach, expect, test, vi } from "vitest";
import { cleanup, fireEvent, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { callsTo, errorAnswer, onRoute, resetHost } from "../common/lib/testHost";
import { missingPage, SETUP_READY } from "../common/lib/testAnswers";
import type { Sent } from "../common/lib/testRoutes";
import { type MissingTrackResult, type MonitorRefusalKind } from "../wire";
import * as copy from "./missingCopy";
import {
  addProgress,
  advance,
  CARD,
  fakeClock,
  listPage,
  MISSING,
  studioNotAsked,
  tabOver,
} from "./testMissingTab";

vi.mock("@cove/runtime/api", () => import("../common/lib/testHost"));
vi.mock("@cove/runtime/components", () => import("./testCoveList"));

beforeEach(() => {
  resetHost();
});

afterEach(() => {
  cleanup();
  vi.useRealTimers();
  window.history.replaceState({}, "", "/");
});

test("offers to add the rest of a studio's scenes, then follows the list as it grows", async () => {
  fakeClock();
  const listing = (instanceCatalogueCount: number) =>
    missingPage({ instanceCatalogueCount, providerCatalogueCount: 1231 });
  tabOver(listing(2));
  const whisparr = studioNotAsked();
  onRoute("POST", `${MISSING}/track`, (): Sent<MissingTrackResult> => {
    whisparr.asked = true;
    return { outcome: "added", refusal: "none", goneQualityProfile: null, libraryPath: null };
  });

  const notice = await screen.findByRole("region", { name: "This list is incomplete" });
  expect(
    within(notice).getByText(
      "Whisparr has 2 of about 1,231 scenes for this studio. Add them all to see what you are missing.",
    ),
  ).toBeDefined();
  expect(within(notice).getByText("This does not monitor or download anything.")).toBeDefined();
  // The notice is the reason the list is empty, so nothing else is drawn to search or page through.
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

test("a request Whisparr did not take is stated in the notice, which still offers the control", async () => {
  tabOver(missingPage({ instanceCatalogueCount: 2, providerCatalogueCount: 154 }));
  studioNotAsked();
  onRoute("POST", `${MISSING}/track`, {
    outcome: "notAdded",
    refusal: "instanceRefused",
    goneQualityProfile: null,
    libraryPath: null,
  });

  await userEvent
    .setup()
    .click(await screen.findByRole("button", { name: "Add all scenes to Whisparr" }));

  expect(await screen.findByText("Whisparr did not add the scenes. Try again.")).toBeDefined();
  expect(screen.getByRole("button", { name: "Add all scenes to Whisparr" })).toBeDefined();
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

test("an add Whisparr cannot place links the settings path in the sentence beneath the reason", async () => {
  const user = userEvent.setup();
  tabOver(missingPage({ refusal: "entityNotInWhisparr" }));
  onRoute("POST", `${MISSING}/track`, {
    outcome: "notAdded",
    refusal: "noAgreedRootForThisEntity",
    goneQualityProfile: null,
    libraryPath: null,
  });

  await user.click(await screen.findByRole("button", { name: "Add to Whisparr…" }));
  await user.click(await screen.findByRole("menuitem", { name: /^Add without monitoring/ }));

  const link = await screen.findByRole("link", { name: "Settings → Extensions → Whisparr Sync" });
  expect(link.getAttribute("href")).toBe("/settings/whisparr-sync");
  expect(link.parentElement?.textContent).toBe(
    'Cove does not know this folder\'s path in Whisparr. Enter it under "Library paths" in Settings → Extensions → Whisparr Sync.',
  );
});

test.each([
  [true, 1],
  [false, 0],
])(
  "an add Whisparr cannot place links the settings path only for an account that can open settings (%s)",
  async (canOpenSettings, links) => {
    const user = userEvent.setup();
    tabOver(
      missingPage({ refusal: "entityNotInWhisparr" }),
      "allScenes",
      "/studios/7",
      SETUP_READY,
      {
        canChangeWhisparr: true,
        canOpenSettings,
      },
    );
    onRoute("POST", `${MISSING}/track`, {
      outcome: "notAdded",
      refusal: "noAgreedRootForThisEntity",
      goneQualityProfile: null,
      libraryPath: null,
    });

    await user.click(await screen.findByRole("button", { name: "Add to Whisparr…" }));
    await user.click(await screen.findByRole("menuitem", { name: /^Add without monitoring/ }));

    const sentence =
      'Cove does not know this folder\'s path in Whisparr. Enter it under "Library paths" in Settings → Extensions → Whisparr Sync.';
    expect(
      await screen.findByText(
        (_, element) =>
          element?.getAttribute("role") === "status" && element.textContent === sentence,
      ),
    ).toBeDefined();
    expect(
      screen.queryAllByRole("link", { name: "Settings → Extensions → Whisparr Sync" }),
    ).toHaveLength(links);
  },
);

test.each<[MonitorRefusalKind, string]>([
  [
    "severalIdentitiesInThisNamespace",
    'Cove has no StashDB ID for this studio. Add it under "Remote IDs" in its Edit dialog.',
  ],
  ["noQualityProfile", copy.WHISPARR_HOLDS_NO_ADD_DEFAULTS],
  ["noRootFolder", copy.WHISPARR_HOLDS_NO_ADD_DEFAULTS],
  ["didNotReachWhisparr", "Whisparr did not add this studio. Nothing was changed. Try again."],
  ["instanceRefused", "Whisparr did not add this studio. Nothing was changed. Try again."],
])("an add refused for %s says why", async (refusal, sentence) => {
  const user = userEvent.setup();
  tabOver(missingPage({ refusal: "entityNotInWhisparr", providerName: "StashDB" }));
  onRoute("POST", `${MISSING}/track`, {
    outcome: "notAdded",
    refusal,
    goneQualityProfile: null,
    libraryPath: null,
  });

  await user.click(await screen.findByRole("button", { name: "Add to Whisparr…" }));
  await user.click(await screen.findByRole("menuitem", { name: /^Add without monitoring/ }));

  expect(await screen.findByText(sentence)).toBeDefined();
});

test("an add in a library path with no root folder names the path", async () => {
  const user = userEvent.setup();
  tabOver(missingPage({ refusal: "entityNotInWhisparr" }));
  onRoute("POST", `${MISSING}/track`, {
    outcome: "notAdded",
    refusal: "noRootFolderInThisLibraryPath",
    goneQualityProfile: null,
    libraryPath: "/archive",
  });

  await user.click(await screen.findByRole("button", { name: "Add to Whisparr…" }));
  await user.click(await screen.findByRole("menuitem", { name: /^Add without monitoring/ }));

  expect(
    await screen.findByText(
      "Whisparr has no root folder for /archive. Add one in Whisparr's Settings → Media Management.",
    ),
  ).toBeDefined();
});

test("an add refused because the chosen quality profile is gone names that profile", async () => {
  const user = userEvent.setup();
  tabOver(missingPage({ refusal: "entityNotInWhisparr" }));
  onRoute("POST", `${MISSING}/track`, {
    outcome: "notAdded",
    refusal: "chosenQualityProfileGone",
    goneQualityProfile: "Any 1080p",
    libraryPath: null,
  });

  await user.click(await screen.findByRole("button", { name: "Add to Whisparr…" }));
  await user.click(await screen.findByRole("menuitem", { name: /^Add without monitoring/ }));

  const link = await screen.findByRole("link", { name: "Settings → Extensions → Whisparr Sync" });
  expect(link.parentElement?.textContent).toBe(
    "Any 1080p is no longer in Whisparr. Choose another quality profile in Settings → Extensions → Whisparr Sync.",
  );
});

test("a refused add names the page's source, and opening the panel again clears it", async () => {
  const user = userEvent.setup();
  tabOver(missingPage({ refusal: "entityNotInWhisparr", providerName: "StashDB" }));
  onRoute("POST", `${MISSING}/track`, {
    outcome: "notAdded",
    refusal: "noIdentityInThisNamespace",
    goneQualityProfile: null,
    libraryPath: null,
  });
  const refusal =
    'Cove has no StashDB ID for this studio. Add it under "Remote IDs" in its Edit dialog.';

  await user.click(await screen.findByRole("button", { name: "Add to Whisparr…" }));
  await user.click(await screen.findByRole("menuitem", { name: /^Add without monitoring/ }));
  expect(await screen.findByText(refusal)).toBeDefined();

  await user.click(screen.getByRole("button", { name: "Add to Whisparr…" }));

  expect(screen.getByRole("menuitem", { name: /^Add without monitoring/ })).toBeDefined();
  expect(screen.queryByText(refusal)).toBeNull();
});

test("an add with no answer says it did not take", async () => {
  const user = userEvent.setup();
  tabOver(missingPage({ refusal: "entityNotInWhisparr" }));
  onRoute("POST", `${MISSING}/track`, errorAnswer(500));

  await user.click(await screen.findByRole("button", { name: "Add to Whisparr…" }));
  await user.click(await screen.findByRole("menuitem", { name: /^Add without monitoring/ }));

  expect(
    await screen.findByText("Whisparr did not add this studio. Nothing was changed. Try again."),
  ).toBeDefined();
});

test("an add sends the way the person confirmed", async () => {
  const user = userEvent.setup();
  tabOver(missingPage({ refusal: "entityNotInWhisparr" }));
  onRoute("POST", `${MISSING}/track`, {
    outcome: "added",
    refusal: "none",
    goneQualityProfile: null,
    libraryPath: null,
  });

  await user.click(await screen.findByRole("button", { name: "Add to Whisparr…" }));
  await user.click(await screen.findByRole("menuitem", { name: /^Monitor new releases/ }));
  await user.click(
    within(screen.getByRole("dialog")).getByRole("button", { name: "Monitor new releases" }),
  );

  await waitFor(() => {
    expect(callsTo("POST", `${MISSING}/track`).map((call) => call.body)).toEqual([
      { mode: "monitorNewReleases" },
    ]);
  });
});

test("an add Whisparr took and Cove could not confirm says so and reads the tab again", async () => {
  const user = userEvent.setup();
  tabOver(missingPage({ refusal: "entityNotInWhisparr" }));
  onRoute("POST", `${MISSING}/track`, {
    outcome: "notConfirmed",
    refusal: "instanceDidNotReportTheChange",
    goneQualityProfile: null,
    libraryPath: null,
  });

  await user.click(await screen.findByRole("button", { name: "Add to Whisparr…" }));
  const reads = callsTo("GET", MISSING).length;
  await user.click(await screen.findByRole("menuitem", { name: /^Add without monitoring/ }));

  expect(
    await screen.findByText(
      "Whisparr accepted the change, but Cove could not confirm it. Reload the page.",
    ),
  ).toBeDefined();
  await waitFor(() => {
    expect(callsTo("GET", MISSING).length).toBeGreaterThan(reads);
  });
});
