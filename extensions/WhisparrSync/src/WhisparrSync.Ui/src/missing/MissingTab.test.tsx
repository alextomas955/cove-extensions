// @vitest-environment jsdom
import { afterEach, beforeEach, expect, test, vi } from "vitest";
import { act, cleanup, render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { callsTo, errorAnswer, hostCalls, onRoute, resetHost } from "../common/lib/testHost";
import {
  missingPage,
  monitoringView,
  permissionDenial,
  SETUP_READY,
  setupFailing,
} from "../common/lib/testAnswers";
import { withQueryClient } from "../common/lib/testQueryClient";
import { answerSetupReadAgain, createSetupQueryClient } from "../common/lib/testSetup";
import { whisparrSyncGetMissingPageQueryKey } from "../wire";
import * as copy from "./missingCopy";
import { canStillGrow, CARD, listPage, MISSING, tabOver } from "./testMissingTab";
import { WhisparrPerformerMissingTab, WhisparrStudioMissingTab } from "./MissingTab";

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

test("says which videos cannot be matched and links to them on the entity's Videos tab", async () => {
  tabOver(
    missingPage({
      cards: [CARD],
      catalogueSize: 1,
      providerName: "StashDB",
      unmatchedVideos: { count: 40, total: 153, sourceDomain: "stashdb.org" },
    }),
  );

  const link = await screen.findByRole("link", { name: "Show these videos" });
  expect(link.parentElement?.textContent).toBe(
    "40 of your 153 videos have no StashDB ID. Cove cannot match them, so some of them can show here as missing. Show these videos",
  );
  const address = new URL(link.getAttribute("href") ?? "", "http://cove");
  expect(address.pathname).toBe("/studios/7");
  expect(address.searchParams.get("tab")).toBe("videos");
  expect(JSON.parse(address.searchParams.get("filters") ?? "")).toEqual({
    remoteIdCriterion: { value: "stashdb.org", modifier: "EXCLUDES" },
  });
});

// Whisparr excludes every scene a new-releases-only studio released before its date, so its list
// stays short of the source's count for good.
test("says only new releases are followed and how to get the older scenes, under Monitor new releases", async () => {
  tabOver(missingPage({ instanceCatalogueCount: 0, providerCatalogueCount: 3806 }), "futureScenes");

  expect(
    await screen.findByText(
      "Whisparr monitors only new releases for this studio. The older scenes are on its exclusion list. To get them, select the Whisparr button beside Edit, then select Monitor all scenes. Then remove the scenes in Whisparr's Settings → Import Lists → Import List Exclusions. Then select Refresh & Scan on the studio's page in Whisparr.",
    ),
  ).toBeDefined();
  expect(screen.queryByText(canStillGrow("0", "3,806"))).toBeNull();
});

test("says the source has no scenes, rather than that every scene is owned, when it counts none", async () => {
  tabOver(
    missingPage({ instanceCatalogueCount: 0, providerCatalogueCount: 0, providerName: "a source" }),
  );

  expect(
    await screen.findByText(
      'a source has no scenes for this studio. Check the ID under "Remote IDs" in its Edit dialog.',
    ),
  ).toBeDefined();
});

test("alerts that the list could not be read when Whisparr did not answer, rather than that every scene is owned", async () => {
  tabOver(missingPage({ refusal: "whisparrCatalogueNotRead", providerName: "a source" }));

  expect((await screen.findByRole("alert")).textContent).toBe(
    "Cove could not read the scenes Whisparr has for this studio. Select Refresh to try again.",
  );
  expect(screen.queryByText("You own every scene a source has for this studio.")).toBeNull();
});

test("a studio with no ID from the source has a Refresh, and no list to search or count", async () => {
  tabOver(missingPage({ refusal: "noProviderIdForEntity" }));

  await waitFor(() => {
    expect(listPage()).toBeNull();
  });
  expect(screen.getByRole("button", { name: "Refresh" })).toBeDefined();
});

test.each([
  ["studio", WhisparrStudioMissingTab],
  ["performer", WhisparrPerformerMissingTab],
] as const)("a %s with several IDs from the source says which to remove", async (kind, Tab) => {
  onRoute(
    "GET",
    `entity/${kind}/7/missing`,
    missingPage({ refusal: "severalProviderIdsForEntity", providerName: "StashDB" }),
  );
  onRoute("GET", `entity/${kind}/7/monitoring`, monitoringView({ monitored: true }));
  render(withQueryClient(<Tab entityId={7} />, createSetupQueryClient(SETUP_READY)));

  expect(
    await screen.findByText(
      `This ${kind} has more than one StashDB ID. Remove the wrong ones under "Remote IDs" in the ${kind}'s Edit dialog.`,
    ),
  ).toBeDefined();
  expect(listPage()).toBeNull();
  expect(screen.getByRole("button", { name: "Refresh" })).toBeDefined();
});

test.each([
  [
    "a studio that now has its ID",
    missingPage({ refusal: "noProviderIdForEntity" }),
    missingPage({ cards: [CARD], catalogueSize: 1 }),
  ],
  [
    "a list that is now too large",
    missingPage({ cards: [CARD], catalogueSize: 1 }),
    missingPage({ refusal: "whisparrCatalogueTooLarge" }),
  ],
])("Refresh keeps the keyboard focus when its answer is %s", async (_, before, after) => {
  const user = userEvent.setup();
  tabOver(before);
  answerSetupReadAgain(SETUP_READY);
  const hadList = before.refusal === "none";
  await waitFor(() => {
    expect(screen.queryByText("Loading…")).toBeNull();
  });
  expect(listPage() !== null).toBe(hadList);
  onRoute("GET", MISSING, after);

  screen.getByRole("button", { name: "Refresh" }).focus();
  await user.keyboard("{Enter}");

  await waitFor(() => {
    expect(listPage() !== null).toBe(!hadList);
  });
  expect(document.activeElement).toBe(await screen.findByRole("button", { name: "Refresh" }));
});

// Whisparr answers the same list again, so reading again cannot clear it.
test("alerts that Whisparr lists more scenes than Cove can read, without asking for a retry", async () => {
  tabOver(missingPage({ refusal: "whisparrCatalogueTooLarge" }));

  expect((await screen.findByRole("alert")).textContent).toBe(
    "Whisparr lists more scenes for this studio than Cove can read, so Cove cannot show which are missing.",
  );
});

test.each([
  [
    "noMetadataProviderConfigured",
    true,
    "Add StashDB in Settings → Data Sources & Data → Metadata Servers.",
    ["Settings → Data Sources & Data → Metadata Servers"],
  ],
  [
    "noMetadataProviderConfigured",
    false,
    "Add StashDB in Settings → Data Sources & Data → Metadata Servers.",
    [],
  ],
  [
    "providerRefusedKey",
    true,
    "StashDB refused Cove's API key. Check it in Settings → Data Sources & Data → Metadata Servers.",
    ["Settings → Data Sources & Data → Metadata Servers"],
  ],
] as const)(
  "for %s, the place is a link only to an account that can open settings (%s)",
  async (refusal, canOpenSettings, sentence, links) => {
    tabOver(
      missingPage({ refusal, providerName: "StashDB" }),
      "allScenes",
      "/studios/7",
      SETUP_READY,
      { canChangeWhisparr: canOpenSettings, canOpenSettings },
    );

    expect(
      await screen.findByText(
        (_, element) => element?.tagName === "P" && element.textContent === sentence,
      ),
    ).toBeDefined();
    expect(screen.queryAllByRole("link").map((link) => link.textContent)).toEqual(links);
  },
);

// Reading again needs the same permission the refused read needed, so it would be refused too.
test("a list read refused for want of the Videos view permission says so alone, with no Refresh", async () => {
  tabOver(missingPage());
  onRoute("GET", MISSING, errorAnswer(403, permissionDenial("videos.read")));

  expect((await screen.findByRole("alert")).textContent).toBe(
    "Your Cove account cannot read this list. It needs the Videos view permission.",
  );
  expect(listPage()).toBeNull();
  expect(screen.queryAllByRole("button")).toEqual([]);
  expect(callsTo("GET", MISSING)).toHaveLength(1);
});

// A failed read keeps the page that landed before it, so the page is still there to draw controls
// from after Cove refuses the read.
test("a refused read after a page landed takes away everything drawn from that page", async () => {
  tabOver(
    missingPage({
      cards: [CARD],
      catalogueSize: 100,
      instanceCatalogueCount: 340,
      providerCatalogueCount: 1205,
      unmatchedVideos: { count: 40, total: 153, sourceDomain: "stashdb.org" },
    }),
  );
  answerSetupReadAgain(SETUP_READY);
  expect(await screen.findByText(canStillGrow("340", "1,205"))).toBeDefined();
  expect(screen.getByRole("button", { name: "Next page" })).toBeDefined();
  onRoute("GET", MISSING, errorAnswer(403, permissionDenial("videos.read")));

  await userEvent.setup().click(screen.getByRole("button", { name: "Refresh" }));

  expect((await screen.findByRole("alert")).textContent).toBe(
    "Your Cove account cannot read this list. It needs the Videos view permission.",
  );
  expect(screen.queryByText(canStillGrow("340", "1,205"))).toBeNull();
  expect(screen.queryByRole("link", { name: "Show these videos" })).toBeNull();
  expect(screen.queryAllByRole("button")).toEqual([]);
});

// Whisparr lists a studio's own scenes and never its sub-studios', so an empty list is the reader
// owning all of them and no setting would add more.
test("says every scene is owned when a studio has nothing missing", async () => {
  tabOver(
    missingPage({
      instanceCatalogueCount: 12,
      providerCatalogueCount: 12,
      providerName: "a source",
    }),
  );

  expect(
    await screen.findByText("You own every scene a source has for this studio."),
  ).toBeDefined();
});

test("a page read without the exclusions shows its cards and warns they may include excluded scenes", async () => {
  tabOver(
    missingPage({
      cards: [CARD],
      catalogueSize: 1,
      refusal: "whisparrExclusionsNotRead",
    }),
  );

  expect(await screen.findByText(CARD.title)).toBeDefined();
  expect(
    screen.getByText(
      "Cove could not read Whisparr's exclusion list. This list can include scenes you excluded. Select Refresh to try again.",
    ),
  ).toBeDefined();
});

test("an open confirmation stays when a read of the page answers that nothing is connected", async () => {
  const user = userEvent.setup();
  onRoute("GET", MISSING, missingPage({ refusal: "entityNotInWhisparr" }));
  onRoute("GET", "entity/studio/7/monitoring", monitoringView({ present: false }));
  window.history.replaceState({}, "", "/studios/7");
  const client = createSetupQueryClient(SETUP_READY);
  render(withQueryClient(<WhisparrStudioMissingTab entityId={7} />, client));
  await user.click(await screen.findByRole("button", { name: "Add to Whisparr…" }));
  await user.click(await screen.findByRole("menuitem", { name: /^Monitor all scenes/ }));
  const dialog = screen.getByRole("dialog");

  onRoute("GET", MISSING, missingPage({ refusal: "noInstanceConnected" }));
  await act(() =>
    client.invalidateQueries({
      queryKey: whisparrSyncGetMissingPageQueryKey({ path: { kind: "studio", coveId: 7 } }),
    }),
  );

  await waitFor(() => {
    expect(screen.queryByRole("button", { name: "Add to Whisparr…" })).toBeNull();
  });
  expect(screen.getByRole("dialog")).toBe(dialog);
});

test("a search that matches nothing offers Clear search, which reads the list without it", async () => {
  tabOver(missingPage(), "allScenes", "/studios/7?wsmQ=nothing");
  onRoute("GET", MISSING, (call) =>
    call.query.has("q") ? missingPage() : missingPage({ cards: [CARD], catalogueSize: 1 }),
  );

  await userEvent.setup().click(await screen.findByRole("button", { name: "Clear search" }));

  expect(await screen.findByText(CARD.title)).toBeDefined();
});

test("a search and a facet that together match nothing offer to clear either", async () => {
  tabOver(missingPage(), "allScenes", "/studios/7?wsmQ=nothing&wsmFilters=year%3A2024");

  expect(await screen.findByRole("button", { name: "Clear filters" })).toBeDefined();
  expect(screen.getByRole("button", { name: "Clear search" })).toBeDefined();
});

test("with nothing connected the tab says so once, in place of the cards and the toolbar", async () => {
  tabOver(
    missingPage({ refusal: "noInstanceConnected" }),
    "allScenes",
    "/studios/7",
    setupFailing({ kind: "connection", subject: null, reason: "notConfigured", agreement: null }),
  );

  // The toolbar draws until the page answers that nothing is connected.
  await waitFor(() => {
    expect(listPage()).toBeNull();
  });
  expect(screen.getAllByRole("note").map((note) => note.textContent)).toEqual([
    "Whisparr is not connected. Connect it in Settings → Extensions → Whisparr Sync.",
  ]);
  expect(
    screen.getAllByRole("link", { name: "Settings → Extensions → Whisparr Sync" }),
  ).toHaveLength(1);
  expect(screen.queryAllByRole("button")).toEqual([]);
});

test("a failed setup check is stated once on the tab, and every card verb carries it", async () => {
  const failing = setupFailing({
    kind: "rootFolders",
    subject: "/data/media",
    reason: "rootNotInCoveLibrary",
    agreement: "nothingResolved",
  });
  tabOver(
    missingPage({
      cards: [CARD],
      catalogueSize: 1,
    }),
    "allScenes",
    "/studios/7",
    failing,
  );

  const reason =
    "Whisparr Sync setup is not finished. The Root folder check failed. Finish the setup in Settings → Extensions → Whisparr Sync.";
  expect((await screen.findByRole("note")).textContent).toBe(reason);
  const monitor = await screen.findByRole("button", {
    name: `Monitor A scene the library does not hold in Whisparr. ${reason}`,
  });
  expect(monitor.getAttribute("aria-disabled")).toBe("true");
  expect(
    screen
      .getByRole("button", { name: `${copy.MISSING_MONITOR_ALL}. ${reason}` })
      .getAttribute("aria-disabled"),
  ).toBe("true");
});

test.each([
  [true, 1],
  [false, 0],
])(
  "a failed setup check links the settings path only for an account that can open settings (%s)",
  async (canOpenSettings, links) => {
    const failing = setupFailing({
      kind: "rootFolders",
      subject: "/data/media",
      reason: "rootNotInCoveLibrary",
      agreement: "nothingResolved",
    });
    tabOver(missingPage({ cards: [CARD], catalogueSize: 1 }), "allScenes", "/studios/7", failing, {
      canChangeWhisparr: true,
      canOpenSettings,
    });

    expect((await screen.findByRole("note")).textContent).toBe(
      "Whisparr Sync setup is not finished. The Root folder check failed. Finish the setup in Settings → Extensions → Whisparr Sync.",
    );
    expect(
      screen.queryAllByRole("link", { name: "Settings → Extensions → Whisparr Sync" }),
    ).toHaveLength(links);
  },
);

test("an account that cannot configure extensions is told so once, and every card verb carries it", async () => {
  const user = userEvent.setup();
  tabOver(
    missingPage({
      cards: [CARD],
      catalogueSize: 1,
    }),
    "allScenes",
    "/studios/7",
    // A setup that is finished would not lift the refusal, so the failed check is not what is said.
    setupFailing({
      kind: "rootFolders",
      subject: "/data/media",
      reason: "rootNotInCoveLibrary",
      agreement: "nothingResolved",
    }),
    { canChangeWhisparr: false, canOpenSettings: false },
  );

  const reason =
    "Your Cove account cannot change Whisparr. It needs permission to configure extensions.";
  expect((await screen.findByRole("note")).textContent).toBe(reason);
  const monitor = await screen.findByRole("button", {
    name: `Monitor A scene the library does not hold in Whisparr. ${reason}`,
  });
  expect(monitor.getAttribute("aria-disabled")).toBe("true");
  expect(
    screen
      .getByRole("button", { name: `${copy.MISSING_MONITOR_ALL}. ${reason}` })
      .getAttribute("aria-disabled"),
  ).toBe("true");

  await user.click(monitor);
  expect(hostCalls.filter((call) => call.method === "POST")).toEqual([]);
});
