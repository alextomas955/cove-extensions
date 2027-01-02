// @vitest-environment jsdom
import { afterEach, expect, test, vi } from "vitest";
import { render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { callsTo, errorAnswer, neverAnswers, onRoute } from "../common/lib/testHost";
import {
  jobStatus,
  missingActionResult,
  missingCard,
  missingPage,
  permissionDenial,
  refusal,
  removalResult,
  sceneDownload,
  setupFailing,
  setupIncomplete,
} from "../common/lib/testAnswers";
import { answerSetupReadAgain } from "../common/lib/testSetup";
import { withQueryClient } from "@cove-extensions/ui-shared/testQueryClient";
import type { DownloadRemovalResult, MissingPageView, MissingSceneActionResult } from "../wire";
import { WhisparrStudioMissingTab } from "./MissingTab";
import { CARD, MISSING, NEIGHBOUR, tabOver } from "./testMissingTab";

vi.mock("@cove/runtime/components", () => import("./testCoveList"));

afterEach(() => window.history.replaceState({}, "", "/"));

test("a press waits on its own card alone, and a refusal puts that card back as it was", async () => {
  const user = userEvent.setup();
  tabOver(missingPage({ cards: [CARD, NEIGHBOUR], catalogueSize: 2 }));
  const answer = Promise.withResolvers<MissingSceneActionResult>();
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

  answer.resolve(missingActionResult({ state: "notAdded", refusal: refusal("instanceRefused") }));

  expect(
    await within(pressed).findByText(
      "Whisparr refused the change, so nothing was changed. The reason is in Whisparr's System → Log Files.",
    ),
  ).toBeDefined();
  expect(within(pressed).queryByText("Monitored")).toBeNull();
  expect(monitorIn(pressed)).toBeNull();
});

test("a card draws what its press answered until the page is read again, then what that read says", async () => {
  tabOver(missingPage({ cards: [CARD], catalogueSize: 1 }));
  const again = Promise.withResolvers<MissingPageView>();
  onRoute("POST", `${MISSING}/${CARD.providerSceneId}/monitor`, missingActionResult());
  const card = await screen.findByRole("article");
  onRoute("GET", MISSING, () => again.promise);

  await userEvent.setup().click(within(card).getByRole("button", { name: /^Monitor / }));
  expect(await within(card).findByText("Monitored")).toBeDefined();

  again.resolve(missingPage({ cards: [{ ...CARD, state: "unmonitored" }], catalogueSize: 1 }));
  expect(await within(card).findByText("Unmonitored")).toBeDefined();
});

test("a search that found no entry says to monitor the scene first, and reads the page again", async () => {
  tabOver(missingPage({ cards: [{ ...CARD, state: "monitored" }], catalogueSize: 1 }));
  onRoute(
    "POST",
    `${MISSING}/${CARD.providerSceneId}/search`,
    missingActionResult({ state: "notAdded", refusal: refusal("whisparrHasNoEntryForScene") }),
  );
  const card = await screen.findByRole("article");

  await userEvent.setup().click(within(card).getByRole("button", { name: /^Search / }));

  expect(await within(card).findByText("Monitor this scene first.")).toBeDefined();
  expect(callsTo("GET", MISSING)).toHaveLength(2);
});

test("a press that Cove stopped changes nothing until the user goes on with it", async () => {
  const user = userEvent.setup();
  const route = `${MISSING}/${CARD.providerSceneId}/monitor` as const;
  tabOver(missingPage({ cards: [CARD], catalogueSize: 1 }));
  onRoute("POST", route, (call) =>
    call.query.get("anyway") === "true"
      ? missingActionResult()
      : missingActionResult({
          state: "notAdded",
          refusal: refusal("libraryMayHaveScene"),
          ownedCopy: { videoId: 41, title: "Road camp" },
        }),
  );
  const card = await screen.findByRole("article");

  await user.click(within(card).getByRole("button", { name: /^Monitor / }));
  const goOn = await within(card).findByRole("button", { name: /^Monitor anyway / });
  expect(within(card).queryByText("Monitored")).toBeNull();

  onRoute("GET", MISSING, missingPage({ cards: [{ ...CARD, state: "monitored" }] }));
  await user.click(goOn);
  expect(await within(card).findByText("Monitored")).toBeDefined();
  expect(within(card).queryByText(/^You may already have this scene/)).toBeNull();
  expect(callsTo("POST", route)).toHaveLength(2);
});

// The change can reach Whisparr and its answer not come back, so the page is read to find out.
test.each<[string, MissingSceneActionResult | ReturnType<typeof errorAnswer>]>([
  ["whose answer was lost", errorAnswer(500)],
  [
    "that did not get through to Whisparr",
    missingActionResult({ state: "notAdded", refusal: refusal("didNotReachWhisparr") }),
  ],
])(
  "a press %s says it did not finish, until a read shows the change was made",
  async (_, answer) => {
    const user = userEvent.setup();
    tabOver(missingPage({ cards: [CARD], catalogueSize: 1 }));
    answerSetupReadAgain();
    onRoute("POST", `${MISSING}/${CARD.providerSceneId}/monitor`, answer);
    const card = await screen.findByRole("article");

    await user.click(within(card).getByRole("button", { name: /^Monitor / }));

    const line = "Cove could not finish the change. Try again.";
    expect(await within(card).findByText(line)).toBeDefined();
    await waitFor(() => expect(callsTo("GET", MISSING)).toHaveLength(2));
    expect(within(card).getByText(line)).toBeDefined();

    onRoute(
      "GET",
      MISSING,
      missingPage({ cards: [{ ...CARD, state: "monitored" }], catalogueSize: 1 }),
    );
    await user.click(screen.getByRole("button", { name: "Refresh" }));

    expect(await within(card).findByText("Monitored")).toBeDefined();
    expect(within(card).queryByText(line)).toBeNull();
  },
);

const EXCLUDED_LIST = "/studios/7?wsmFilters=status%3Aexcluded";

test("Exclude takes the card and its count off the list before the list is read again, and says where it went", async () => {
  const user = userEvent.setup();
  const card = { ...CARD, sceneUrl: "https://stashdb.org/scenes/card" };
  tabOver(missingPage({ cards: [card, NEIGHBOUR], catalogueSize: 2 }));
  onRoute(
    "POST",
    `${MISSING}/${CARD.providerSceneId}/exclude`,
    missingActionResult({ state: "excluded" }),
  );
  await user.click(await screen.findByRole("button", { name: `Select ${NEIGHBOUR.title}` }));
  onRoute("GET", MISSING, neverAnswers);

  await user.click(screen.getByRole("button", { name: `Exclude ${CARD.title} in Whisparr` }));
  await user.click(within(screen.getByRole("dialog")).getByRole("button", { name: "Exclude" }));

  const title = await screen.findByRole("link", { name: CARD.title });
  expect(title.getAttribute("href")).toBe("https://stashdb.org/scenes/card");
  const line = title.closest<HTMLElement>("[role='status']");
  // Without the joiner that keeps the link's icon beside the title.
  expect(line?.textContent.replace("\u2060", "")).toBe(
    `${CARD.title} is excluded. To bring it back, select Filters → Status → Excluded, then Remove exclusion.`,
  );
  expect(screen.getAllByRole("article")).toHaveLength(1);
  expect(screen.getByText("1 in all")).toBeDefined();
  expect(document.activeElement?.contains(line)).toBe(true);
  expect(document.activeElement).not.toBe(document.body);
  // The ticks of the other cards stay.
  expect(screen.getByRole("button", { name: `Deselect ${NEIGHBOUR.title}` })).toBeDefined();
});

test("an Exclude that Whisparr refused leaves the card and says why on it", async () => {
  tabOver(missingPage({ cards: [CARD], catalogueSize: 1 }));
  onRoute(
    "POST",
    `${MISSING}/${CARD.providerSceneId}/exclude`,
    missingActionResult({ state: "notAdded", refusal: refusal("instanceRefused") }),
  );
  const card = await screen.findByRole("article");

  const user = userEvent.setup();
  await user.click(within(card).getByRole("button", { name: /^Exclude / }));
  await user.click(within(screen.getByRole("dialog")).getByRole("button", { name: "Exclude" }));

  expect(
    await within(card).findByText(
      "Whisparr refused the request. The reason is in Whisparr's System → Log Files.",
    ),
  ).toBeDefined();
  expect(screen.queryByText(/is excluded/)).toBeNull();
});

// A scene that was excluded in Whisparr itself can still be monitored there.
test.each([
  ["unmonitored", "is no longer excluded, but that does not monitor it."],
  ["monitored", "is no longer excluded. Whisparr monitors it and can download it."],
] as const)(
  "Remove exclusion takes the card off the excluded scenes, and says of one left %s: %s",
  async (state, says) => {
    tabOver(
      missingPage({ cards: [{ ...CARD, state: "excluded" }], catalogueSize: 1, excludedCount: 1 }),
      EXCLUDED_LIST,
    );
    onRoute(
      "POST",
      `${MISSING}/${CARD.providerSceneId}/remove-exclusion`,
      missingActionResult({ state }),
    );
    await screen.findByRole("article");
    expect(screen.queryByRole("button", { name: /all listed/ })).toBeNull();
    onRoute("GET", MISSING, missingPage());

    await userEvent
      .setup()
      .click(screen.getByRole("button", { name: `Remove exclusion of ${CARD.title} in Whisparr` }));

    const line = (await screen.findByText(CARD.title)).closest("[role='status']");
    expect(line?.textContent).toBe(`${CARD.title} ${says}`);
    expect(screen.queryByRole("article")).toBeNull();
  },
);

test("Remove exclusion for the ticked excluded scenes is sent without a confirmation", async () => {
  const user = userEvent.setup();
  tabOver(
    missingPage({ cards: [{ ...CARD, state: "excluded" }], catalogueSize: 1, excludedCount: 1 }),
    EXCLUDED_LIST,
  );
  onRoute("POST", `${MISSING}/bulk-monitor`, { jobId: "job-1" });
  onRoute("GET", "/api/jobs/job-1", jobStatus("running"));
  await user.click(await screen.findByRole("button", { name: `Select ${CARD.title}` }));

  await user.click(screen.getByRole("button", { name: "Remove exclusion" }));

  await waitFor(() => expect(callsTo("POST", `${MISSING}/bulk-monitor`)).toHaveLength(1));
  expect(callsTo("POST", `${MISSING}/bulk-monitor`)[0]?.body).toEqual({
    providerSceneIds: [CARD.providerSceneId],
    verb: "removeExclusion",
  });
});

const RENAMING_FAILS = setupFailing({ kind: "renaming", reason: "renameFoldersOn" });

// The setup was ready when the tab read it, and a check failed before the press reached the server.
test("a card press refused for the setup reads it again, and the tab names the failed check", async () => {
  tabOver(missingPage({ cards: [CARD], catalogueSize: 1 }));
  onRoute("GET", "setup", RENAMING_FAILS);
  onRoute(
    "POST",
    `${MISSING}/${CARD.providerSceneId}/monitor`,
    errorAnswer(409, setupIncomplete("File renaming")),
  );
  const card = await screen.findByRole("article");

  await userEvent.setup().click(within(card).getByRole("button", { name: /^Monitor / }));

  expect((await screen.findByRole("note")).textContent).toContain("Fix the File renaming check");
  expect(
    within(card).getByText("Whisparr Sync setup is not finished.", {
      exact: false,
    }).textContent,
  ).toBe(
    "Whisparr Sync setup is not finished. Finish it in Settings → Extensions → Whisparr Sync. Nothing was changed.",
  );
});

test("a card press refused for a permission says on the card which one is missing", async () => {
  tabOver(missingPage({ cards: [CARD], catalogueSize: 1 }));
  onRoute(
    "POST",
    `${MISSING}/${CARD.providerSceneId}/monitor`,
    errorAnswer(403, permissionDenial("com.alextomas955.whisparrsync.use")),
  );
  const card = await screen.findByRole("article");

  await userEvent.setup().click(within(card).getByRole("button", { name: /^Monitor / }));

  expect(
    await within(card).findByText(
      "To make changes in Whisparr, you need permission to use Whisparr Sync.",
    ),
  ).toBeDefined();
});

const REMOVE_DOWNLOAD = `${MISSING}/${CARD.providerSceneId}/remove-download` as const;
const DOWNLOADING = missingCard({
  title: CARD.title,
  state: "monitored",
  downloads: [sceneDownload()],
});

async function removeFromCard(user: ReturnType<typeof userEvent.setup>): Promise<HTMLElement> {
  const card = (await screen.findAllByRole("article"))[0];
  await user.click(within(card).getByRole("button", { name: /^Remove the download of / }));
  const dialog = screen.getByRole("dialog");
  await user.click(within(dialog).getByRole("button", { name: "Remove download" }));
  return card;
}

test("a removal unmonitors its card alone, and the line takes the focus of the x", async () => {
  const user = userEvent.setup();
  const neighbour = missingCard({ ...NEIGHBOUR, state: "monitored", downloads: [sceneDownload()] });
  tabOver(missingPage({ cards: [DOWNLOADING, neighbour], catalogueSize: 2 }));
  onRoute("POST", REMOVE_DOWNLOAD, removalResult());
  await screen.findAllByRole("article");
  onRoute(
    "GET",
    MISSING,
    missingPage({ cards: [{ ...CARD, state: "unmonitored" }, neighbour], catalogueSize: 2 }),
  );

  const card = await removeFromCard(user);

  const line = await within(card).findByText("Download removed. The scene is not monitored.");
  expect(within(card).getByText("Unmonitored")).toBeDefined();
  expect(document.activeElement?.contains(line)).toBe(true);
  expect(callsTo("POST", REMOVE_DOWNLOAD)).toHaveLength(1);

  await user.keyboard("{Enter}");
  expect(callsTo("POST", `${MISSING}/${CARD.providerSceneId}/monitor`)).toEqual([]);
  const other = screen.getAllByRole("article")[1];
  expect(within(other).getByText("Downloading 45%")).toBeDefined();
});

test("a removal that still runs when the user comes back to the tab holds its card, and tells what it did", async () => {
  const running = Promise.withResolvers<DownloadRemovalResult>();
  onRoute("POST", REMOVE_DOWNLOAD, () => running.promise);
  const neighbour = missingCard({ ...NEIGHBOUR, state: "monitored" });
  const page = missingPage({ cards: [DOWNLOADING, neighbour], catalogueSize: 2 });
  const { client, unmount } = tabOver(page);
  await removeFromCard(userEvent.setup());
  unmount();

  render(withQueryClient(<WhisparrStudioMissingTab entityId={7} />, client));

  const [card, other] = await screen.findAllByRole("article");
  const unmonitorIn = (one: HTMLElement) =>
    within(one).getByRole("button", { name: /^Unmonitor / });
  expect(unmonitorIn(card).getAttribute("aria-disabled")).toBe("true");
  expect(unmonitorIn(other).getAttribute("aria-disabled")).toBeNull();

  onRoute(
    "GET",
    MISSING,
    missingPage({ cards: [{ ...CARD, state: "unmonitored" }, neighbour], catalogueSize: 2 }),
  );
  running.resolve(removalResult());

  expect(
    await within(card).findByText("Download removed. The scene is not monitored."),
  ).toBeDefined();
  expect(
    within(card)
      .getByRole("button", { name: /^Monitor / })
      .getAttribute("aria-disabled"),
  ).toBeNull();
});

test("a removal that did not reach Whisparr says so beside the download that goes on", async () => {
  tabOver(missingPage({ cards: [DOWNLOADING], catalogueSize: 1 }));
  onRoute(
    "POST",
    REMOVE_DOWNLOAD,
    removalResult({
      outcome: "nothingChanged",
      refusal: refusal("didNotReachWhisparr"),
    }),
  );

  const card = await removeFromCard(userEvent.setup());

  expect(
    await within(card).findByText("Cove could not finish the change. Try again."),
  ).toBeDefined();
  expect(within(card).getByText("Downloading 45%")).toBeDefined();
});

test("a removal that Cove refused for the account changes nothing", async () => {
  tabOver(missingPage({ cards: [DOWNLOADING], catalogueSize: 1 }));
  answerSetupReadAgain();
  onRoute("POST", REMOVE_DOWNLOAD, errorAnswer(403, permissionDenial("files.delete")));

  const card = await removeFromCard(userEvent.setup());

  expect(
    await within(card).findByText(
      "You need the Files delete permission to remove downloads. Nothing was changed.",
    ),
  ).toBeDefined();
  expect(within(card).getByText("Downloading 45%")).toBeDefined();
});
