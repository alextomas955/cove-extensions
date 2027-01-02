// @vitest-environment jsdom
import { afterEach, expect, test, vi } from "vitest";
import { act, render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { callsTo, errorAnswer, hostCalls, neverAnswers, onRoute } from "../common/lib/testHost";
import {
  FULL_ACCESS,
  missingCard,
  missingPage,
  monitoringView,
  permissionDenial,
  sceneDownload,
  SETUP_READY,
  setupFailing,
} from "../common/lib/testAnswers";
import { withQueryClient } from "@cove-extensions/ui-shared/testQueryClient";
import { answerSetupReadAgain, createSetupQueryClient } from "../common/lib/testSetup";
import { whisparrSyncGetMissingPageQueryKey, whisparrSyncGetSetupCheckQueryKey } from "../wire";
import { WAITING_HREF } from "../common/ui/copy";
import * as copy from "./missingCopy";
import { canStillGrow, CARD, listPage, MISSING, studioNotAsked, tabOver } from "./testMissingTab";
import { WhisparrPerformerMissingTab, WhisparrStudioMissingTab } from "./MissingTab";

vi.mock("@cove/runtime/components", () => import("./testCoveList"));

afterEach(() => window.history.replaceState({}, "", "/"));

test("says which videos cannot be matched and links to them on the entity's Videos tab", async () => {
  tabOver(
    missingPage({
      cards: [CARD],
      catalogueSize: 1,
      providerName: "StashDB",
      unmatchedVideos: { count: 40, total: 153, sourceDomain: "stashdb.org" },
    }),
  );

  const link = await screen.findByRole("link", { name: "show these videos" });
  expect(link.parentElement?.textContent).toBe(
    "40 of your 153 videos have no StashDB ID, so some of them may show here as missing. To add the IDs, show these videos, select them, then select Research.",
  );
  const address = new URL(link.getAttribute("href") ?? "", "http://cove");
  expect(address.pathname).toBe("/studios/7");
  expect(address.searchParams.get("tab")).toBe("videos");
  expect(JSON.parse(address.searchParams.get("filters") ?? "")).toEqual({
    remoteIdCriterion: { value: "stashdb.org", modifier: "EXCLUDES" },
  });
});

test("says the source has no scenes, rather than that every scene is owned, when it counts none", async () => {
  tabOver(
    missingPage({ instanceCatalogueCount: 0, providerCatalogueCount: 0, providerName: "a source" }),
  );

  expect(
    await screen.findByText(
      'a source has no scenes for this studio. Check the ID under "Remote IDs" in the studio\'s Edit dialog.',
    ),
  ).toBeDefined();
});

test("alerts that the list could not be read when Whisparr did not answer, rather than that every scene is owned", async () => {
  tabOver(missingPage({ refusal: "whisparrCatalogueNotRead", providerName: "a source" }));

  expect((await screen.findByRole("alert")).textContent).toBe(
    "Cove could not read the scenes Whisparr has for this studio. Select Refresh to try again.",
  );
  expect(screen.queryByText("You have every scene a source has for this studio.")).toBeNull();
});

const WHISPARR_DOWN = setupFailing({ kind: "connection", reason: "unreachable" });

test.each([
  ["Whisparr did not answer", missingPage({ refusal: "whisparrCatalogueNotRead" })],
  ["the read itself failed", errorAnswer(500)],
])("with Whisparr down and no list to show, the tab says so once: %s", async (_, answer) => {
  tabOver(missingPage(), "/studios/7", WHISPARR_DOWN);
  onRoute("GET", MISSING, answer);

  expect((await screen.findByRole("alert")).textContent).toBe(
    "Cove could not reach Whisparr. Check that Whisparr is running. Select Refresh to try again.",
  );
  expect(screen.queryByRole("note")).toBeNull();
  expect(listPage()).toBeNull();
  expect(screen.getByRole("button", { name: "Refresh" })).toBeDefined();
});

test("with Whisparr down and an older list on screen, one line says so and the actions say why", async () => {
  tabOver(
    missingPage({ cards: [CARD], catalogueSize: 1, refusal: "whisparrExclusionsNotRead" }),
    "/studios/7",
    WHISPARR_DOWN,
  );

  const card = await screen.findByRole("article");
  expect(screen.getAllByRole("note").map((note) => note.textContent)).toEqual([
    "Cove could not reach Whisparr, so this list may be out of date. Check that Whisparr is running, then select Refresh.",
  ]);
  expect(screen.queryByRole("alert")).toBeNull();
  const reason = "Cove could not reach Whisparr. Check that Whisparr is running.";
  expect(within(card).getByRole("button", { name: /^Monitor / }).title).toBe(
    `Monitor ${CARD.title} in Whisparr. ${reason}`,
  );
});

test("excluded scenes that were not read are not shown as none, and Clear filters leads back to the list", async () => {
  tabOver(missingPage(), "/studios/7?wsmFilters=status%3Aexcluded&wsmQ=scene");
  onRoute("GET", MISSING, (call) =>
    call.query.has("filters")
      ? missingPage({ refusal: "whisparrExcludedScenesNotRead" })
      : missingPage({ cards: [CARD], catalogueSize: 1 }),
  );

  expect((await screen.findByRole("alert")).textContent).toBe(
    "Cove could not read Whisparr's exclusion list, so it cannot show the excluded scenes. Select Refresh to try again.",
  );
  expect(screen.queryByText(/in all$/)).toBeNull();
  expect(screen.queryByRole("button", { name: "Clear search" })).toBeNull();
  await userEvent.setup().click(screen.getByRole("button", { name: "Clear filters" }));

  expect(await screen.findByText(CARD.title)).toBeDefined();
});

test("a studio with no ID from the source has a Refresh, and no list to search or count", async () => {
  tabOver(missingPage({ refusal: "noProviderIdForEntity" }));

  await waitFor(() => expect(listPage()).toBeNull());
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
  await waitFor(() => expect(screen.queryByText("Loading…")).toBeNull());
  expect(listPage() !== null).toBe(hadList);
  onRoute("GET", MISSING, after);

  screen.getByRole("button", { name: "Refresh" }).focus();
  await user.keyboard("{Enter}");

  await waitFor(() => expect(listPage() !== null).toBe(!hadList));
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
    "To see this list, add StashDB with its API key in Settings → Data Sources & Data → Metadata Servers.",
  ],
  [
    "providerRefusedKey",
    "StashDB refused Cove's API key. Check it in Settings → Data Sources & Data → Metadata Servers.",
  ],
] as const)("for %s, says what to change and where", async (refusal, sentence) => {
  tabOver(missingPage({ refusal, providerName: "StashDB" }));

  // A place the sentence names is a link, so only the line around it holds the whole sentence.
  expect(
    await screen.findByText(
      (_, element) => element?.tagName === "P" && element.textContent === sentence,
    ),
  ).toBeDefined();
});

// Reading again needs the same permission the refused read needed, so it would be refused too.
test("a list read refused for want of the Videos view permission says so alone, with no Refresh", async () => {
  tabOver(missingPage());
  onRoute("GET", MISSING, errorAnswer(403, permissionDenial("videos.read")));

  expect((await screen.findByRole("alert")).textContent).toBe(
    "You need the Videos view permission to see this list.",
  );
  expect(listPage()).toBeNull();
  expect(screen.queryAllByRole("button")).toEqual([]);
  expect(callsTo("GET", MISSING)).toHaveLength(1);
});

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
    "You need the Videos view permission to see this list.",
  );
  expect(screen.queryByText(canStillGrow("340", "1,205"))).toBeNull();
  expect(screen.queryByRole("link", { name: "show these videos" })).toBeNull();
  expect(screen.queryAllByRole("button")).toEqual([]);
});

test("says the list covers one studio while the page includes sub-studio content", async () => {
  const line = "This list covers this studio only. Each sub-studio has its own Missing tab.";
  tabOver(missingPage({ cards: [CARD], catalogueSize: 1 }), "/studios/7?includeSubStudios=true");
  expect(await screen.findByText(line)).toBeDefined();

  // Cove's own router sends this event for the page's toggle.
  window.history.replaceState({}, "", "/studios/7");
  act(() => {
    window.dispatchEvent(new Event("cove-locationchange"));
  });

  expect(screen.queryByText(line)).toBeNull();
});

test("says nothing of sub-studios on a performer's tab", async () => {
  onRoute("GET", "entity/performer/7/missing", missingPage({ cards: [CARD], catalogueSize: 1 }));
  onRoute("GET", "entity/performer/7/monitoring", monitoringView({ monitored: true }));
  window.history.replaceState({}, "", "/performers/7?includeSubStudios=true");
  render(withQueryClient(<WhisparrPerformerMissingTab entityId={7} />, createSetupQueryClient()));

  expect(await screen.findByText(CARD.title)).toBeDefined();
  expect(screen.queryByText(/sub-studio/)).toBeNull();
});

test("says every scene is owned when a studio has nothing missing", async () => {
  tabOver(
    missingPage({
      instanceCatalogueCount: 12,
      providerCatalogueCount: 12,
      providerName: "a source",
    }),
  );

  expect(
    await screen.findByText("You have every scene a source has for this studio."),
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
      "Cove could not read Whisparr's exclusion list, so excluded scenes may show here. Select Refresh to try again.",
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

  await waitFor(() =>
    expect(screen.queryByRole("button", { name: "Add to Whisparr…" })).toBeNull(),
  );
  expect(screen.getByRole("dialog")).toBe(dialog);
});

test("a search that matches nothing offers Clear search, which reads the list without it", async () => {
  tabOver(missingPage(), "/studios/7?wsmQ=nothing");
  onRoute("GET", MISSING, (call) =>
    call.query.has("q") ? missingPage() : missingPage({ cards: [CARD], catalogueSize: 1 }),
  );

  await userEvent.setup().click(await screen.findByRole("button", { name: "Clear search" }));

  expect(await screen.findByText(CARD.title)).toBeDefined();
});

test("a search and a facet that together match nothing offer to clear either", async () => {
  tabOver(missingPage(), "/studios/7?wsmQ=nothing&wsmFilters=year%3A2024");

  expect(await screen.findByRole("button", { name: "Clear filters" })).toBeDefined();
  expect(screen.getByRole("button", { name: "Clear search" })).toBeDefined();
});

test.each([
  [
    "notConfigured",
    "Whisparr is not connected. Connect it in Settings → Extensions → Whisparr Sync.",
    1,
  ],
  [
    "versionTooOld",
    "Whisparr is too old for Whisparr Sync. Update Whisparr to the latest version.",
    0,
  ],
] as const)(
  "with no usable Whisparr the tab says why once, in place of the cards and the toolbar: %s",
  async (reason, sentence, links) => {
    tabOver(
      missingPage({ refusal: "noInstanceConnected" }),
      "/studios/7",
      setupFailing({ kind: "connection", reason }),
    );

    await waitFor(() => expect(listPage()).toBeNull());
    expect(screen.getAllByRole("note").map((note) => note.textContent)).toEqual([sentence]);
    expect(
      screen.queryAllByRole("link", { name: "Settings → Extensions → Whisparr Sync" }),
    ).toHaveLength(links);
    expect(screen.queryAllByRole("button")).toEqual([]);
  },
);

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
    "/studios/7",
    failing,
  );

  const reason =
    "Whisparr Sync setup is not finished. Fix the Root folder check in Settings → Extensions → Whisparr Sync.";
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
    tabOver(missingPage({ cards: [CARD], catalogueSize: 1 }), "/studios/7", failing, {
      canChangeWhisparr: true,
      canConfigure: true,
      canOpenSettings,
      canEditVideos: true,
    });

    expect((await screen.findByRole("note")).textContent).toBe(
      "Whisparr Sync setup is not finished. Fix the Root folder check in Settings → Extensions → Whisparr Sync.",
    );
    expect(
      screen.queryAllByRole("link", { name: "Settings → Extensions → Whisparr Sync" }),
    ).toHaveLength(links);
  },
);

test("a setup still being checked draws no warning, and Refresh turns until it is known", async () => {
  onRoute("GET", MISSING, missingPage({ cards: [CARD], catalogueSize: 1 }));
  onRoute("GET", "entity/studio/7/monitoring", monitoringView({ monitored: true }));
  onRoute("GET", "setup", neverAnswers);
  const client = createSetupQueryClient(SETUP_READY, FULL_ACCESS);
  client.removeQueries({ queryKey: whisparrSyncGetSetupCheckQueryKey() });
  render(withQueryClient(<WhisparrStudioMissingTab entityId={7} />, client));

  const checking = "Checking the Whisparr Sync setup";
  await screen.findByText("1 in all");
  const refresh = screen.getByRole("button", { name: `Refresh. ${checking}` });
  expect(refresh.getAttribute("aria-disabled")).toBe("true");
  expect(
    screen
      .getByRole("button", { name: `${copy.MISSING_MONITOR_ALL}. ${checking}` })
      .getAttribute("aria-disabled"),
  ).toBe("true");
  expect(screen.queryByRole("note")).toBeNull();

  act(() => {
    client.setQueryData(whisparrSyncGetSetupCheckQueryKey(), SETUP_READY);
  });
  const ready = await screen.findByRole("button", { name: "Refresh" });
  expect(ready.getAttribute("aria-disabled")).not.toBe("true");
  expect(screen.queryByRole("note")).toBeNull();
});

test("an account that cannot use Whisparr Sync is told so once, and every card verb carries it", async () => {
  const user = userEvent.setup();
  tabOver(
    missingPage({
      cards: [CARD],
      catalogueSize: 1,
    }),
    "/studios/7",
    // A finished setup would not lift the refusal.
    setupFailing({
      kind: "rootFolders",
      subject: "/data/media",
      reason: "rootNotInCoveLibrary",
      agreement: "nothingResolved",
    }),
    { canChangeWhisparr: false, canConfigure: false, canOpenSettings: false, canEditVideos: false },
  );

  const reason = "To make changes in Whisparr, you need permission to use Whisparr Sync.";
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

test.each([
  [true, {}],
  [false, { canOpenSettings: false }],
  [false, { canConfigure: false }],
])(
  "a scene whose download needs a decision leads to the list: %s, with %o",
  async (leads, access) => {
    onRoute("GET", "waiting/count", { downloads: 5, files: 2, hasUnlistedFiles: false });
    const blocked = missingCard({
      ...CARD,
      state: "monitored",
      downloads: [
        sceneDownload({
          stage: "importBlocked",
          percent: null,
          reason: "Manual Import required.",
          canBeRemoved: false,
          needsADecision: true,
        }),
      ],
    });
    tabOver(missingPage({ cards: [blocked] }), undefined, undefined, {
      ...FULL_ACCESS,
      ...access,
    });

    expect(
      await screen.findByText(/^5 downloads in all of Whisparr need a decision\./),
    ).toBeDefined();
    const links = screen.queryAllByRole("link", { name: /^Review/ });
    expect(links.map((link) => [link.textContent, link.getAttribute("href")])).toEqual(
      leads
        ? [
            ["Review the downloads that need a decision", WAITING_HREF],
            [`Review download for ${CARD.title}`, WAITING_HREF],
          ]
        : [],
    );
  },
);

test("the lines above the list stand in order: what to fix, what waits, what is incomplete", async () => {
  onRoute("GET", "waiting/count", { downloads: 5, files: 2, hasUnlistedFiles: false });
  const waits = missingCard({ ...CARD, downloads: [sceneDownload({ needsADecision: true })] });
  tabOver(
    missingPage({
      cards: [waits],
      catalogueSize: 1,
      instanceCatalogueCount: 2,
      providerCatalogueCount: 154,
      unmatchedVideos: { count: 40, total: 153, sourceDomain: "stashdb.org" },
    }),
    "/studios/7?includeSubStudios=true",
    setupFailing({ kind: "renaming", reason: "renameFoldersOn" }),
  );
  studioNotAsked();

  const stuck = await screen.findByText(/^5 downloads in all of Whisparr need a decision\./);
  const lines = [
    screen.getByRole("note"),
    stuck,
    await screen.findByRole("region", { name: "This list is incomplete" }),
    screen.getByRole("link", { name: "show these videos" }),
    screen.getByText(copy.THIS_STUDIO_ONLY),
  ];
  for (const [index, line] of lines.slice(1).entries()) {
    expect(lines[index].compareDocumentPosition(line)).toBe(Node.DOCUMENT_POSITION_FOLLOWING);
  }
});

test("a list without such a scene does not ask for the count", async () => {
  tabOver(missingPage({ cards: [CARD] }));
  await screen.findByText(CARD.title);

  expect(callsTo("GET", "waiting/count")).toEqual([]);
});
