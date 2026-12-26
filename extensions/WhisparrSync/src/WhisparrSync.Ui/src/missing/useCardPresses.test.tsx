// @vitest-environment jsdom
import { afterEach, beforeEach, expect, test, vi } from "vitest";
import { cleanup, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { callsTo, errorAnswer, onRoute, resetHost } from "../common/lib/testHost";
import {
  missingPage,
  permissionDenial,
  setupFailing,
  setupIncomplete,
} from "../common/lib/testAnswers";
import { answerSetupReadAgain } from "../common/lib/testSetup";
import type { MissingPageView, MissingSceneActionResult } from "../wire";
import { CARD, MISSING, NEIGHBOUR, tabOver } from "./testMissingTab";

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

test("a card draws what its press answered until the page is read again, then what that read says", async () => {
  tabOver(missingPage({ cards: [CARD], catalogueSize: 1 }));
  const again = Promise.withResolvers<MissingPageView>();
  onRoute("POST", `${MISSING}/${CARD.providerSceneId}/monitor`, {
    state: "monitored",
    refusal: "none",
    searchIsWithWhisparr: false,
    goneQualityProfile: null,
    libraryPath: null,
  });
  const card = await screen.findByRole("article");
  onRoute("GET", MISSING, () => again.promise);

  await userEvent.setup().click(within(card).getByRole("button", { name: /^Monitor / }));
  expect(await within(card).findByText("Monitored")).toBeDefined();

  again.resolve(missingPage({ cards: [{ ...CARD, state: "unmonitored" }], catalogueSize: 1 }));
  expect(await within(card).findByText("Unmonitored")).toBeDefined();
});

// Cove's server drops the list it holds, so the read shows the list as Whisparr has it now.
test("a search that found no entry says to monitor the scene first, and reads the page again", async () => {
  tabOver(missingPage({ cards: [{ ...CARD, state: "monitored" }], catalogueSize: 1 }));
  onRoute("POST", `${MISSING}/${CARD.providerSceneId}/search`, {
    state: "notAdded",
    refusal: "whisparrHasNoEntryForScene",
    searchIsWithWhisparr: false,
    goneQualityProfile: null,
    libraryPath: null,
  });
  const card = await screen.findByRole("article");

  await userEvent.setup().click(within(card).getByRole("button", { name: /^Search / }));

  expect(await within(card).findByText("Monitor this scene first.")).toBeDefined();
  expect(callsTo("GET", MISSING)).toHaveLength(2);
});

// The change can reach Whisparr and its answer not come back, so the page is read to find out.
test.each<[string, MissingSceneActionResult | ReturnType<typeof errorAnswer>]>([
  ["whose answer was lost", errorAnswer(500)],
  [
    "that did not get through to Whisparr",
    {
      state: "notAdded",
      refusal: "didNotReachWhisparr",
      searchIsWithWhisparr: false,
      goneQualityProfile: null,
      libraryPath: null,
    },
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
    await waitFor(() => {
      expect(callsTo("GET", MISSING)).toHaveLength(2);
    });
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

const RENAMING_FAILS = setupFailing({
  kind: "renaming",
  subject: null,
  reason: "renameFoldersOn",
  agreement: null,
});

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

  expect((await screen.findByRole("note")).textContent).toContain("File renaming check failed");
  expect(
    within(card).getByText("Nothing was changed. Whisparr Sync setup is not finished.", {
      exact: false,
    }).textContent,
  ).toBe(
    "Nothing was changed. Whisparr Sync setup is not finished. Finish the setup in Settings → Extensions → Whisparr Sync.",
  );
});

test("a card press refused for a permission says on the card which one is missing", async () => {
  tabOver(missingPage({ cards: [CARD], catalogueSize: 1 }));
  onRoute(
    "POST",
    `${MISSING}/${CARD.providerSceneId}/monitor`,
    errorAnswer(403, permissionDenial("extensions.configure")),
  );
  const card = await screen.findByRole("article");

  await userEvent.setup().click(within(card).getByRole("button", { name: /^Monitor / }));

  expect(
    await within(card).findByText(
      "Your Cove account cannot change Whisparr. It needs permission to configure extensions.",
    ),
  ).toBeDefined();
});
