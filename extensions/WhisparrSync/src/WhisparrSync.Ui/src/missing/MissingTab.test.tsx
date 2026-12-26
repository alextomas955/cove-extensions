// @vitest-environment jsdom
import { afterEach, beforeEach, expect, test, vi } from "vitest";
import { useCallback, useEffect, useState, type ReactNode } from "react";
import { act, cleanup, fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import {
  callsTo,
  errorAnswer,
  hostCalls,
  neverAnswers,
  onRoute,
  resetHost,
} from "../common/lib/testHost";
import {
  FULL_ACCESS,
  jobStatus,
  missingCard,
  missingPage,
  monitoringView,
  permissionDenial,
  SETUP_READY,
  setupFailing,
  SOURCE_UNREACHABLE,
  YEAR,
} from "../common/lib/testAnswers";
import { withQueryClient } from "../common/lib/testQueryClient";
import type { Sent } from "../common/lib/testRoutes";
import { answerSetupReadAgain, createSetupQueryClient } from "../common/lib/testSetup";
import {
  whisparrSyncGetMissingPageQueryKey,
  type AccessView,
  type BulkJobStatus,
  type MissingPageView,
  type MissingSceneActionResult,
  type MissingTrackResult,
  type MonitorRefusalKind,
  type MonitorScope,
  type SetupCheckView,
} from "../wire";
import type * as Host from "@cove/runtime/components";

vi.mock("@cove/runtime/api", () => import("../common/lib/testHost"));

// Cove's list page as far as this tab depends on it: the count or what stands in for it, the search,
// the sort, one Remove button per filter in force, the operations, the selection bar, the page
// numbers, and nothing in place of the list while it loads and after it failed. A list that got
// shorter is moved to its last page. No page is turned while the count is pending.
const ListPage: typeof Host.ListPage = ({
  title,
  filter,
  onFilterChange,
  totalCount,
  isLoading = false,
  summaryLoading = false,
  totalCountPending = false,
  error,
  children,
  sortOptions = [],
  criteriaDefinitions = [],
  objectFilter = {},
  onObjectFilterChange,
  selectedIds = new Set(),
  onSelectAll,
  onInvertSelection,
  onSelectNone,
  selectAllLabel,
  selectionActions,
  selectionMetadata,
  renderOperations,
}) => {
  const { page = 1, perPage = 1 } = filter;
  const lastPage = Math.max(1, Math.ceil(totalCount / perPage));
  const settled = !isLoading && error == null;
  useEffect(() => {
    if (settled && !totalCountPending && page > lastPage)
      onFilterChange({ ...filter, page: lastPage });
  });

  return (
    <section aria-label={title}>
      <span>
        {isLoading || summaryLoading
          ? "Loading…"
          : settled
            ? `${String(totalCount)} in all`
            : "Unavailable"}
      </span>
      <input
        aria-label="Search list"
        defaultValue={filter.q}
        onBlur={(event) => {
          onFilterChange({ ...filter, q: event.target.value || undefined, page: 1 });
        }}
      />
      <select
        aria-label="Primary sort"
        value={filter.sort}
        onChange={(event) => {
          onFilterChange({ ...filter, sort: event.target.value, page: 1 });
        }}
      >
        {sortOptions.map(({ value, label }) => (
          <option key={value} value={value}>
            {label}
          </option>
        ))}
      </select>
      {criteriaDefinitions
        .filter(({ filterKey }) => filterKey in objectFilter)
        .map(({ filterKey, label }) => (
          <button
            key={filterKey}
            type="button"
            aria-label={`Remove filter: ${label}`}
            onClick={() => {
              // Cove reports a filter change and then a move to the first page, as two calls.
              onObjectFilterChange?.(
                Object.fromEntries(
                  Object.entries(objectFilter).filter(([key]) => key !== filterKey),
                ),
              );
              onFilterChange({ ...filter, page: 1 });
            }}
          />
        ))}
      {renderOperations?.()}
      {selectedIds.size === 0 ? null : (
        <div role="group" aria-label="Selection actions">
          <span>{selectedIds.size} selected</span>
          {selectionMetadata}
          <button type="button" onClick={onSelectAll}>
            {selectAllLabel}
          </button>
          <button type="button" onClick={onInvertSelection}>
            Invert
          </button>
          <button type="button" onClick={onSelectNone}>
            Deselect all
          </button>
          {selectionActions}
        </div>
      )}
      {settled && lastPage > 1 ? (
        <button
          type="button"
          onClick={() => {
            if (!totalCountPending) onFilterChange({ ...filter, page: page + 1 });
          }}
        >
          Next page
        </button>
      ) : null}
      {settled ? children : null}
    </section>
  );
};

vi.mock("@cove/runtime/components", async (importOriginal) => ({
  ConfirmDialog: (await importOriginal<typeof import("@cove/runtime/components")>()).ConfirmDialog,
  CoverImage: () => null,
  navigateToUrl: () => true,
  EntityCardGrid: ({ children }: { children: ReactNode }) => children,
  ListPage: (props: Host.ListPageProps) => <ListPage {...props} />,
  // A tick and a clear. Cove's own range selection is not modelled.
  useMultiSelect: () => {
    const [selectedIds, setSelectedIds] = useState<ReadonlySet<string>>(new Set());
    return {
      selectedIds,
      toggle: (id: string) => {
        setSelectedIds(new Set([...selectedIds, id]));
      },
      selectIds: useCallback((ids: Iterable<string>) => {
        setSelectedIds(new Set(ids));
      }, []),
      selectNone: useCallback(() => {
        setSelectedIds(new Set());
      }, []),
    };
  },
}));

const { WhisparrPerformerMissingTab, WhisparrStudioMissingTab } = await import("./MissingTab");

const CARD = missingCard({ title: "A scene the library does not hold" });
const copy = await import("../common/ui/copy");

/** The line above the cards while Whisparr can still be adding the studio's scenes. */
function canStillGrow(listed: string, counted: string): string {
  return `Whisparr has ${listed} of about ${counted} scenes for this studio. It can still be adding scenes. This list updates by itself.`;
}

/** What the notice states once Whisparr was asked for the scenes, or its count rose. */
function addProgress(listed: string, counted: string): string {
  return `Whisparr has ${listed} of about ${counted} scenes for this studio so far. This can take several minutes. The list updates by itself.`;
}

beforeEach(() => {
  resetHost();
});

afterEach(() => {
  cleanup();
  vi.useRealTimers();
  window.history.replaceState({}, "", "/");
});

function tabOver(
  view: Sent<MissingPageView>,
  scope: MonitorScope = "allScenes",
  address = "/studios/7",
  setup: SetupCheckView = SETUP_READY,
  access: AccessView = FULL_ACCESS,
) {
  onRoute("GET", "entity/studio/7/missing", view);
  onRoute(
    "GET",
    "entity/studio/7/monitoring",
    monitoringView({ monitored: true, scope, readsCatalogue: true }),
  );
  window.history.replaceState({}, "", address);
  render(
    withQueryClient(
      <WhisparrStudioMissingTab entityId={7} />,
      createSetupQueryClient(setup, access),
    ),
  );
}

function listPage(): HTMLElement | null {
  return screen.queryByRole("region", { name: "Missing" });
}

test("states both figures while Whisparr lists fewer than the source counts", async () => {
  tabOver(
    missingPage({
      instanceCatalogueCount: 340,
      providerCatalogueCount: 1205,
      cards: [CARD],
      catalogueSize: 12,
    }),
  );

  expect(await screen.findByText(canStillGrow("340", "1,205"))).toBeDefined();
});

// The server holds the instance's list between page reads. Refresh is the read that asks for it
// again, so the server answers it with the list as it has grown since.
test("Refresh reads the instance's list again, and the first read takes the held one", async () => {
  const arriving = {
    cards: [CARD],
    catalogueSize: 12,
    providerCatalogueCount: 1205,
  };
  tabOver(missingPage({ ...arriving, instanceCatalogueCount: 340 }));
  onRoute("GET", "entity/studio/7/missing", (call) =>
    missingPage({
      ...arriving,
      instanceCatalogueCount: call.query.get("fresh") === "true" ? 600 : 340,
    }),
  );

  expect(await screen.findByText(canStillGrow("340", "1,205"))).toBeDefined();
  await userEvent.setup().click(screen.getByRole("button", { name: "Refresh" }));

  expect(await screen.findByText(addProgress("600", "1,205"))).toBeDefined();
});

// After Whisparr comes back, the setup reading and the monitoring read still hold the answers from
// while it was down. The server answers every read from a held setup reading that found Whisparr
// unreachable, so the setup is read again before the list.
test("Refresh reads the setup again, then the list and the entity's monitoring", async () => {
  tabOver(
    missingPage(),
    "allScenes",
    "/studios/7",
    setupFailing({
      kind: "connection",
      subject: null,
      reason: "unreachable",
      agreement: null,
    }),
  );
  answerSetupReadAgain(SETUP_READY);
  await waitFor(() => {
    expect(callsTo("GET", "entity/studio/7/monitoring")).toHaveLength(1);
  });
  expect(screen.getByRole("note").textContent).toBe(
    "Cove could not reach Whisparr. Check that Whisparr is running.",
  );
  const before = hostCalls.length;

  await userEvent.setup().click(screen.getByRole("button", { name: "Refresh" }));

  await waitFor(() => {
    expect(screen.queryByRole("note")).toBeNull();
  });
  await waitFor(() => {
    expect(callsTo("GET", "entity/studio/7/monitoring")).toHaveLength(2);
  });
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

// The real clock keeps running, so a scripted reply still settles while the interval is faked.
function fakeClock(): void {
  vi.useFakeTimers({ shouldAdvanceTime: true });
}

async function advance(ms: number): Promise<void> {
  await act(() => vi.advanceTimersByTimeAsync(ms));
}

const MISSING = "entity/studio/7/missing";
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

// Whisparr creates a studio by itself when one of its scenes is added, and does not read in the rest.
function studioNotAsked(): { asked: boolean } {
  const whisparr = { asked: false };
  onRoute("GET", "entity/studio/7/monitoring", () =>
    monitoringView({ readsCatalogue: whisparr.asked }),
  );
  return whisparr;
}

test("offers to add the rest of a studio's scenes, then follows the list as it grows", async () => {
  fakeClock();
  const listing = (instanceCatalogueCount: number) =>
    missingPage({ instanceCatalogueCount, providerCatalogueCount: 1231 });
  tabOver(listing(2));
  const whisparr = studioNotAsked();
  onRoute("POST", "entity/studio/7/missing/track", (): Sent<MissingTrackResult> => {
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
  expect(callsTo("POST", "entity/studio/7/missing/track")[0].body).toEqual({ mode: "trackOnly" });
  onRoute("GET", MISSING, listing(600));
  await advance(15_000);
  expect(await screen.findByText(addProgress("600", "1,231"))).toBeDefined();
});

test("a request Whisparr did not take is stated in the notice, which still offers the control", async () => {
  tabOver(missingPage({ instanceCatalogueCount: 2, providerCatalogueCount: 154 }));
  studioNotAsked();
  onRoute("POST", "entity/studio/7/missing/track", {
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

test("says older scenes can be absent above the cards of a studio monitored for new releases", async () => {
  tabOver(
    missingPage({
      cards: [CARD],
      catalogueSize: 1,
      instanceCatalogueCount: 3,
      providerCatalogueCount: 3806,
    }),
    "futureScenes",
  );

  expect(
    await screen.findByText(
      "Whisparr monitors only new releases for this studio. Older scenes can be absent from this list.",
    ),
  ).toBeDefined();
});

// One exclusion in Whisparr keeps its list short of the source's count for good, so a count that
// stops moving is taken as final rather than as scenes still to come.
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

test("no count is stated before the first read answers", async () => {
  tabOver(missingPage({ cards: [CARD], catalogueSize: 12 }));

  expect(screen.getByText("Loading…")).toBeDefined();
  expect(await screen.findByText("12 in all")).toBeDefined();
});

test.each([
  ["the source did not answer", missingPage({ refusal: "providerUnreachable" })],
  ["Cove's own route failed", errorAnswer(500)],
])("a search whose read failed states no count and can still be changed: %s", async (_, answer) => {
  const user = userEvent.setup();
  tabOver(missingPage(), "allScenes", "/studios/7?wsmQ=sea");
  onRoute("GET", MISSING, (call) =>
    call.query.get("q") === "sea" ? answer : missingPage({ cards: [CARD], catalogueSize: 12 }),
  );

  expect(await screen.findByRole("alert")).toBeDefined();
  expect(screen.queryByText(/in all$/)).toBeNull();

  await user.clear(screen.getByRole("textbox", { name: "Search list" }));
  await user.tab();

  expect(await screen.findByText("12 in all")).toBeDefined();
  expect(screen.queryByRole("alert")).toBeNull();
});

test("while a search is read, its count is not stated and no page of it is asked for", async () => {
  const user = userEvent.setup();
  tabOver(missingPage({ cards: [CARD], catalogueSize: 412 }));
  const answer = Promise.withResolvers<Sent<MissingPageView>>();
  onRoute("GET", MISSING, (call) =>
    call.query.get("q") === "sea"
      ? answer.promise
      : missingPage({ cards: [CARD], catalogueSize: 412 }),
  );
  expect(await screen.findByText("412 in all")).toBeDefined();

  await user.type(screen.getByRole("textbox", { name: "Search list" }), "sea");
  await user.tab();

  expect(await screen.findByText("Loading…")).toBeDefined();
  expect(screen.getByText(CARD.title)).toBeDefined();
  await user.click(screen.getByRole("button", { name: "Next page" }));
  expect(lastRead()).toBe("page=1&perPage=40&q=sea");

  answer.resolve(missingPage({ cards: [CARD], catalogueSize: 3 }));
  expect(await screen.findByText("3 in all")).toBeDefined();
});

test("while the next page is read, the count stays", async () => {
  const user = userEvent.setup();
  tabOver(missingPage({ cards: [CARD], catalogueSize: 412 }));
  await screen.findByText("412 in all");
  onRoute("GET", MISSING, neverAnswers);

  await user.click(screen.getByRole("button", { name: "Next page" }));

  await waitFor(() => {
    expect(lastRead()).toBe("page=2&perPage=40");
  });
  expect(screen.getByText("412 in all")).toBeDefined();
});

test("a studio with no ID from the source has a Refresh, and no list to search or count", async () => {
  tabOver(missingPage({ refusal: "noProviderIdForEntity" }));

  await waitFor(() => {
    expect(listPage()).toBeNull();
  });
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
  [true, ["Settings → Data Sources & Data → Metadata Servers"]],
  [false, []],
])(
  "with no metadata server in Cove, the place is a link only to an account that can open settings (%s)",
  async (canOpenSettings, links) => {
    tabOver(
      missingPage({ refusal: "noMetadataProviderConfigured", providerName: "StashDB" }),
      "allScenes",
      "/studios/7",
      SETUP_READY,
      { canChangeWhisparr: canOpenSettings, canOpenSettings },
    );

    const sentence = "Add StashDB in Settings → Data Sources & Data → Metadata Servers.";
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
  onRoute("GET", "entity/studio/7/missing", errorAnswer(403, permissionDenial("videos.read")));

  expect((await screen.findByRole("alert")).textContent).toBe(
    "Your Cove account cannot read this list. It needs the Videos view permission.",
  );
  expect(listPage()).toBeNull();
  expect(screen.queryAllByRole("button")).toEqual([]);
});

// A failed read keeps the page that landed before it, so the page is still there to draw controls
// from after Cove refuses the read.
test("a refused read after a page landed takes away the pager and the gap line too", async () => {
  tabOver(
    missingPage({
      cards: [CARD],
      catalogueSize: 100,
      instanceCatalogueCount: 340,
      providerCatalogueCount: 1205,
    }),
  );
  answerSetupReadAgain(SETUP_READY);
  expect(await screen.findByText(canStillGrow("340", "1,205"))).toBeDefined();
  expect(screen.getByRole("button", { name: "Next page" })).toBeDefined();
  onRoute("GET", "entity/studio/7/missing", errorAnswer(403, permissionDenial("videos.read")));

  await userEvent.setup().click(screen.getByRole("button", { name: "Refresh" }));

  expect((await screen.findByRole("alert")).textContent).toBe(
    "Your Cove account cannot read this list. It needs the Videos view permission.",
  );
  expect(screen.queryByText(canStillGrow("340", "1,205"))).toBeNull();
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

test("a Refresh that fails keeps the cards on screen and says they are the last ones read", async () => {
  const onePage = missingPage({
    cards: [CARD],
    catalogueSize: 1,
  });
  tabOver(onePage);
  onRoute("GET", "entity/studio/7/missing", (call) =>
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

const NEIGHBOUR = missingCard({
  providerSceneId: "9d1f0e5c-0000-4000-8000-000000000002",
  title: "Its neighbour",
});

test("a press waits on its own card alone, and a refusal puts that card back as it was", async () => {
  const user = userEvent.setup();
  tabOver(missingPage({ cards: [CARD, NEIGHBOUR], catalogueSize: 2 }));
  const answer = Promise.withResolvers<Sent<MissingSceneActionResult>>();
  onRoute("POST", `${MISSING}/${CARD.providerSceneId}/monitor`, () => answer.promise);

  const [pressed, neighbour] = await screen.findAllByRole("article");
  const monitorIn = (card: HTMLElement) =>
    within(card)
      .getByRole("button", { name: /^Monitor / })
      .getAttribute("aria-disabled");
  await user.click(within(pressed).getByRole("button", { name: /^Monitor / }));

  expect(monitorIn(pressed)).toBe("true");
  expect(within(pressed).getByText("Working")).toBeDefined();
  expect(within(pressed).queryByText("Monitored")).toBeNull();
  expect(monitorIn(neighbour)).toBeNull();

  answer.resolve({
    state: "notAdded",
    refusal: "instanceRefused",
    searchIsWithWhisparr: false,
    goneQualityProfile: null,
    libraryPath: null,
  });

  expect(
    await within(pressed).findByText(
      "Whisparr refused the change. Nothing was changed. The reason is in Whisparr's System → Log Files.",
    ),
  ).toBeDefined();
  expect(within(pressed).queryByText("Monitored")).toBeNull();
  expect(monitorIn(pressed)).toBeNull();
});

test("a card's add refused because the chosen quality profile is gone names that profile", async () => {
  tabOver(missingPage({ cards: [CARD] }));
  onRoute("POST", `${MISSING}/${CARD.providerSceneId}/monitor`, {
    state: "notAdded",
    refusal: "chosenQualityProfileGone",
    searchIsWithWhisparr: false,
    goneQualityProfile: "Any 1080p",
    libraryPath: null,
  });

  const card = await screen.findByRole("article");
  await userEvent.setup().click(within(card).getByRole("button", { name: /^Monitor / }));

  await waitFor(() => {
    expect(card.textContent).toContain(
      "Any 1080p is no longer in Whisparr. Choose another quality profile in Settings → Extensions → Whisparr Sync.",
    );
  });
});

async function monitorTheSelection(user: ReturnType<typeof userEvent.setup>): Promise<void> {
  await user.click(await screen.findByRole("button", { name: `Select ${CARD.title}` }));
  await user.click(screen.getByRole("button", { name: "Monitor" }));
  await user.click(within(screen.getByRole("dialog")).getByRole("button", { name: "Monitor" }));
}

/** Cove's selection bar, which stays in view however far the list is scrolled. */
function selectionBar(): HTMLElement {
  return screen.getByRole("group", { name: "Selection actions" });
}

test("a run that was not started says why in the selection bar, and above the cards once nothing is ticked", async () => {
  const user = userEvent.setup();
  tabOver(missingPage({ cards: [CARD], catalogueSize: 1, providerName: "a source" }));
  onRoute("POST", `${MISSING}/bulk-monitor`, SOURCE_UNREACHABLE);

  await monitorTheSelection(user);

  const reason = "Cove could not reach a source. Select Refresh to try again.";
  expect(await within(selectionBar()).findByText(reason)).toBeDefined();
  expect(screen.getAllByText(reason)).toHaveLength(1);

  await user.click(screen.getByRole("button", { name: "Deselect all" }));

  expect(screen.getByText(reason)).toBeDefined();
});

const RED = "var(--color-red-400)";
const AMBER = "var(--color-amber-400)";
/** The muted line takes its colour from a class. */
const NEUTRAL = "";

test.each<[string, BulkJobStatus, string, string]>([
  [
    "left scenes unchanged",
    jobStatus("completed", {
      summary: "1 scene monitored, 2 refused by Whisparr.",
      entitiesTotal: 3,
      entitiesRefused: 2,
    }),
    "1 scene monitored, 2 refused by Whisparr.",
    AMBER,
  ],
  [
    "failed before its first scene",
    jobStatus("failed", {
      error: "Nothing was changed. Whisparr is not connected.",
      summary: "Nothing was changed. Whisparr is not connected.",
    }),
    "Nothing was changed. Whisparr is not connected.",
    RED,
  ],
  [
    "failed with no summary",
    jobStatus("failed", { error: "Whisparr stopped answering." }),
    "Whisparr stopped answering.",
    RED,
  ],
  [
    "was cancelled",
    jobStatus("cancelled", { summary: "1 scene monitored, then cancelled.", entitiesTotal: 3 }),
    "1 scene monitored, then cancelled.",
    AMBER,
  ],
  ["was cancelled before it started", jobStatus("cancelled"), "The job was cancelled.", AMBER],
  [
    "skipped scenes",
    jobStatus("completed", {
      summary: "Nothing was unmonitored. Whisparr does not have the scene.",
      entitiesTotal: 1,
      entitiesRefused: 0,
      entitiesPassedOver: 1,
    }),
    "Nothing was unmonitored. Whisparr does not have the scene.",
    NEUTRAL,
  ],
])(
  "a run that %s says so in the selection bar, which it keeps open",
  async (_named, ended, line, color) => {
    const user = userEvent.setup();
    tabOver(missingPage({ cards: [CARD], catalogueSize: 1 }));
    onRoute("POST", `${MISSING}/bulk-monitor`, { jobId: "job-1", refusal: "none" });
    onRoute("GET", "job-status/job-1", ended);

    await monitorTheSelection(user);

    expect((await screen.findByText(line)).style.color).toBe(color);
    // The list is read again after the run, and the bar outlasts that.
    await waitFor(() => {
      expect(callsTo("GET", MISSING)).toHaveLength(2);
    });
    await user.click(within(selectionBar()).getByRole("button", { name: "Monitor" }));
    expect(within(selectionBar()).getByText(line)).toBeDefined();
    expect(screen.getAllByText(line)).toHaveLength(1);
  },
);

test.each<[string, BulkJobStatus, string, string]>([
  [
    "for every ticked scene says that it started",
    jobStatus("completed", {
      summary: "Whisparr is searching for 1 scene.",
      entitiesTotal: 1,
      entitiesApplied: 1,
      entitiesRefused: 0,
      entitiesPassedOver: 0,
    }),
    "Whisparr is searching for 1 scene.",
    NEUTRAL,
  ],
  [
    "that was cancelled says that Whisparr can still start it",
    jobStatus("cancelled"),
    "The job was cancelled. Whisparr can still start the search.",
    AMBER,
  ],
])("a search %s, and keeps the ticks", async (_named, ended, said, color) => {
  const user = userEvent.setup();
  tabOver(missingPage({ cards: [CARD], catalogueSize: 1 }));
  onRoute("POST", `${MISSING}/bulk-monitor`, { jobId: "job-1", refusal: "none" });
  onRoute("GET", "job-status/job-1", ended);

  await user.click(await screen.findByRole("button", { name: `Select ${CARD.title}` }));
  await user.click(within(selectionBar()).getByRole("button", { name: "Search" }));
  await user.click(within(screen.getByRole("dialog")).getByRole("button", { name: "Search" }));

  const line = await within(selectionBar()).findByText(said);
  expect(line.style.color).toBe(color);
});

test("a job whose status could not be followed keeps the ticks and says so", async () => {
  fakeClock();
  const user = userEvent.setup();
  tabOver(missingPage({ cards: [CARD], catalogueSize: 1 }));
  onRoute("POST", `${MISSING}/bulk-monitor`, { jobId: "job-1", refusal: "none" });
  onRoute("GET", "job-status/job-1", () => Promise.reject(new Error("nothing answered")));

  await monitorTheSelection(user);

  // Past the last read that the follow sends before it gives up.
  await advance(15_000);

  // The place the sentence names is a link, so no one element holds the whole sentence.
  await waitFor(() => {
    expect(selectionBar().textContent).toContain(
      "Cove could not read the job's result. Check Settings → Operations → Jobs.",
    );
  });
});

const OLDER = missingCard({ providerSceneId: "a-2023-scene", title: "A scene from 2023" });

// The studio's list, which holds one more scene without its year filter than with it.
function tabFilteredTo2024(
  wholeList: () => Sent<MissingPageView> | Promise<Sent<MissingPageView>>,
): void {
  tabOver(missingPage(), "allScenes", "/studios/7?wsmFilters=year%3A2024");
  onRoute("GET", MISSING, (call) =>
    call.query.has("filters")
      ? missingPage({
          cards: [CARD],
          catalogueSize: 1,
          facets: [YEAR],
        })
      : wholeList(),
  );
}

const WHOLE_LIST = missingPage({
  cards: [CARD, OLDER],
  catalogueSize: 2,
  facets: [YEAR],
});

test("Monitor all listed waits for the list a cleared filter asks for, then confirms its count", async () => {
  const user = userEvent.setup();
  const answer = Promise.withResolvers<Sent<MissingPageView>>();
  tabFilteredTo2024(() => answer.promise);
  await screen.findByText(CARD.title);

  await user.click(screen.getByRole("button", { name: "Remove filter: Year" }));

  const held = screen.getByRole("button", {
    name: `${copy.MISSING_MONITOR_ALL}. ${copy.MISSING_LIST_IS_BEING_READ}`,
  });
  await user.click(held);
  expect(screen.queryByRole("dialog")).toBeNull();

  answer.resolve(WHOLE_LIST);
  await user.click(await screen.findByRole("button", { name: copy.MISSING_MONITOR_ALL }));
  expect(screen.getByRole("dialog").textContent).toContain(copy.monitorAllConfirmation(2));
});

test("a run over a filtered list marks no card once the filter is cleared", async () => {
  const user = userEvent.setup();
  tabFilteredTo2024(() => WHOLE_LIST);
  onRoute("POST", `${MISSING}/monitor-all`, { jobId: "job-1", refusal: "none" });
  onRoute("GET", "job-status/job-1", jobStatus("running"));
  await screen.findByText(CARD.title);

  await user.click(screen.getByRole("button", { name: copy.MISSING_MONITOR_ALL }));
  await user.click(
    within(screen.getByRole("dialog")).getByRole("button", { name: copy.MISSING_MONITOR_ALL }),
  );
  expect(await screen.findByText(copy.WORKING_IN_WHISPARR)).toBeDefined();

  await user.click(screen.getByRole("button", { name: "Remove filter: Year" }));

  expect(await screen.findByText(OLDER.title)).toBeDefined();
  expect(screen.queryByText(copy.WORKING_IN_WHISPARR)).toBeNull();
});

const FIVE_PAGES = missingPage({ cards: [CARD, NEIGHBOUR], catalogueSize: 200 });

function lastRead(): string {
  return callsTo("GET", MISSING).at(-1)?.query.toString() ?? "";
}

test("the search and the sort read the first page of the list they ask for", async () => {
  const user = userEvent.setup();
  tabOver(FIVE_PAGES, "allScenes", "/studios/7?wsmPage=3");
  await screen.findByText(CARD.title);
  expect(lastRead()).toBe("page=3&perPage=40");

  await user.selectOptions(screen.getByRole("combobox", { name: "Primary sort" }), "Title");
  await waitFor(() => {
    expect(lastRead()).toBe("page=1&perPage=40&sort=title-desc");
  });

  await user.type(screen.getByRole("textbox", { name: "Search list" }), "sea");
  await user.tab();
  await waitFor(() => {
    expect(lastRead()).toBe("page=1&perPage=40&sort=title-desc&q=sea");
  });
});

test("Select shown, Invert and Deselect all act on the cards on the page", async () => {
  const user = userEvent.setup();
  tabOver(FIVE_PAGES);
  await user.click(await screen.findByRole("button", { name: `Select ${CARD.title}` }));
  const press = (name: string) => user.click(screen.getByRole("button", { name }));
  const selected = () =>
    screen
      .queryAllByRole("button", { name: /^Deselect (?!all)/ })
      .map((one) => one.getAttribute("aria-label"));

  await press("Invert");
  expect(selected()).toEqual([`Deselect ${NEIGHBOUR.title}`]);
  await press("Select shown");
  expect(selected()).toEqual([`Deselect ${CARD.title}`, `Deselect ${NEIGHBOUR.title}`]);
  await press("Deselect all");
  expect(selected()).toEqual([]);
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

test("an add Whisparr cannot place links the settings path in the sentence beneath the reason", async () => {
  const user = userEvent.setup();
  tabOver(missingPage({ refusal: "entityNotInWhisparr" }));
  onRoute("POST", "entity/studio/7/missing/track", {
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
    onRoute("POST", "entity/studio/7/missing/track", {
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
  ["severalIdentitiesInThisNamespace", copy.NO_PROVIDER_ID_FOR_ENTITY],
  ["noQualityProfile", copy.WHISPARR_HOLDS_NO_ADD_DEFAULTS],
  ["noRootFolder", copy.WHISPARR_HOLDS_NO_ADD_DEFAULTS],
  ["didNotReachWhisparr", copy.ADD_TO_WHISPARR_DID_NOT_TAKE],
  ["instanceRefused", copy.ADD_TO_WHISPARR_DID_NOT_TAKE],
])("an add refused for %s says why", async (refusal, sentence) => {
  const user = userEvent.setup();
  tabOver(missingPage({ refusal: "entityNotInWhisparr", providerName: "StashDB" }));
  onRoute("POST", "entity/studio/7/missing/track", {
    outcome: "notAdded",
    refusal,
    goneQualityProfile: null,
    libraryPath: null,
  });

  await user.click(await screen.findByRole("button", { name: "Add to Whisparr…" }));
  await user.click(await screen.findByRole("menuitem", { name: /^Add without monitoring/ }));

  expect(
    await screen.findByText(
      sentence.replace("{provider}", "StashDB").replace("{entity}", "this studio"),
    ),
  ).toBeDefined();
});

test("an add in a library path with no root folder names the path", async () => {
  const user = userEvent.setup();
  tabOver(missingPage({ refusal: "entityNotInWhisparr" }));
  onRoute("POST", "entity/studio/7/missing/track", {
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

test("a card's add in a library path with no root folder names the path", async () => {
  tabOver(missingPage({ cards: [CARD] }));
  onRoute("POST", `${MISSING}/${CARD.providerSceneId}/monitor`, {
    state: "notAdded",
    refusal: "noRootFolderInThisLibraryPath",
    searchIsWithWhisparr: false,
    goneQualityProfile: null,
    libraryPath: "/archive",
  });

  const card = await screen.findByRole("article");
  await userEvent.setup().click(within(card).getByRole("button", { name: /^Monitor / }));

  expect(
    await within(card).findByText(
      "Whisparr has no root folder for /archive. Add one in Whisparr's Settings → Media Management.",
    ),
  ).toBeDefined();
});

test("an add refused because the chosen quality profile is gone names that profile", async () => {
  const user = userEvent.setup();
  tabOver(missingPage({ refusal: "entityNotInWhisparr" }));
  onRoute("POST", "entity/studio/7/missing/track", {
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
  onRoute("POST", "entity/studio/7/missing/track", {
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
  onRoute("POST", "entity/studio/7/missing/track", errorAnswer(500));

  await user.click(await screen.findByRole("button", { name: "Add to Whisparr…" }));
  await user.click(await screen.findByRole("menuitem", { name: /^Add without monitoring/ }));

  expect(
    await screen.findByText("Whisparr did not add this studio. Nothing was changed. Try again."),
  ).toBeDefined();
});

test("an add sends the way the person confirmed", async () => {
  const user = userEvent.setup();
  tabOver(missingPage({ refusal: "entityNotInWhisparr" }));
  onRoute("POST", "entity/studio/7/missing/track", {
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
    expect(callsTo("POST", "entity/studio/7/missing/track").map((call) => call.body)).toEqual([
      { mode: "monitorNewReleases" },
    ]);
  });
});

test("an add Whisparr took and Cove could not confirm says so and reads the tab again", async () => {
  const user = userEvent.setup();
  tabOver(missingPage({ refusal: "entityNotInWhisparr" }));
  onRoute("POST", "entity/studio/7/missing/track", {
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

test("a search that matches nothing offers Clear search, which reads the list without it", async () => {
  tabOver(missingPage(), "allScenes", "/studios/7?wsmQ=nothing");
  onRoute("GET", "entity/studio/7/missing", (call) =>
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

test("an address past the end of the list opens the last page", async () => {
  tabOver(missingPage(), "allScenes", "/studios/7?wsmPage=7");
  onRoute("GET", "entity/studio/7/missing", (call) =>
    call.query.get("page") === "7"
      ? missingPage({ catalogueSize: 6 })
      : missingPage({
          cards: [CARD],
          catalogueSize: 6,
        }),
  );

  expect(await screen.findByText(CARD.title)).toBeDefined();
  // The first page is the address with no page in it.
  expect(new URLSearchParams(window.location.search).get("wsmPage")).toBeNull();
});

test("states nothing where the source answered no figure", async () => {
  tabOver(
    missingPage({
      instanceCatalogueCount: 340,
      providerCatalogueCount: null,
      cards: [CARD],
      catalogueSize: 12,
    }),
  );

  await screen.findByText(CARD.title);
  expect(screen.queryAllByRole("status").filter((one) => one.textContent !== "")).toEqual([]);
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
    SETUP_READY,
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
