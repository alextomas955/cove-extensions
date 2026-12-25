// @vitest-environment jsdom
import { afterEach, beforeEach, expect, test, vi } from "vitest";
import { cleanup, render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { callsTo, jsonResponse, onRoute, resetHost } from "../common/lib/testHost";
import { withQueryClient } from "../common/lib/testQueryClient";
import { answerSetup, setupFailing, setupRenaming } from "../common/lib/testSetup";
import type {
  FolderAgreementView,
  ImportBannerView,
  RenamingActionOutcome,
  SetupCheckView,
  SyncPreviewRead,
  WhisparrHealthView,
  WhisparrRenamingView,
  WhisparrSyncSettingsView,
} from "../wire";

vi.mock("@cove/runtime/api", () => import("../common/lib/testHost"));

const { WhisparrSyncPage } = await import("./WhisparrSyncPage");

beforeEach(() => {
  resetHost();
  onRoute("GET", "access", { canChangeWhisparr: true, canOpenSettings: true });
  onRoute("GET", "settings", {
    upgradeBehavior: "add",
    webAddress: "",
    linkAfterScan: false,
    performersInWhisparr: "inScenesYouOwn",
    connection: {
      address: "http://whisparr:6969",
      keyIsSet: true,
      recordedVersion: null,
      lastReachableAtUtc: null,
    },
  } satisfies WhisparrSyncSettingsView);
  onRoute("GET", "callback/status", () => jsonResponse({}, 500));
  onRoute("GET", "whisparr-health", { outcome: "read", messages: [] } satisfies WhisparrHealthView);
  onRoute("GET", "addressing/folder-mappings", { roots: [] } satisfies FolderAgreementView);
  onRoute("GET", "import/banner", {
    roots: [],
    recordsContained: 0,
    lastContainedAtUtc: null,
  } satisfies ImportBannerView);
  onRoute("GET", "sync/preview", {
    view: null,
    refusal: "none",
    syncRunning: false,
    recountFailed: false,
    lastSyncedAt: null,
  } satisfies SyncPreviewRead);
});

afterEach(cleanup);

const NOTHING: WhisparrRenamingView = {
  renamerActive: false,
  renameMoviesTurnedOff: false,
  renameScenesTurnedOff: false,
  renameFoldersTurnedOff: false,
  acknowledged: false,
};
const RENAMER_ON = setupRenaming({
  renamerActive: true,
  renameMoviesTurnedOff: true,
  renameScenesTurnedOff: true,
});
const RENAMER_OFF = setupRenaming({ renamerActive: false, renameScenesTurnedOff: true });

async function openPage(setup: SetupCheckView, card = "Whisparr Sync is set up") {
  answerSetup(setup);
  render(withQueryClient(<WhisparrSyncPage />));
  await screen.findByRole("heading", { name: card });
  return userEvent.setup();
}

const buttonsIn = (notice: HTMLElement) =>
  within(notice)
    .queryAllByRole("button")
    .map((button) => button.textContent);

// The server answers an action with what it records afterwards, and the next reading says the same.
function answerAction(outcome: RenamingActionOutcome, renaming: WhisparrRenamingView) {
  onRoute("POST", "setup/renaming", () => {
    answerSetup(setupRenaming(renaming));
    return jsonResponse({ outcome, renaming });
  });
}

test.each([
  [
    "every setting",
    setupRenaming({ ...RENAMER_ON.renaming, renameFoldersTurnedOff: true }),
    "Cove turned off Rename Scenes, Rename Movies and Automatically Rename Folders and Files in Whisparr, so that only Renamer names files.",
  ],
  [
    "folders only",
    setupRenaming({ renamerActive: true, renameFoldersTurnedOff: true }),
    "Cove turned off Automatically Rename Folders and Files in Whisparr, so that only Renamer names files.",
  ],
  [
    "scenes only",
    setupRenaming({ renamerActive: true, renameScenesTurnedOff: true }),
    "Cove turned off Rename Scenes in Whisparr, so that only Renamer names files.",
  ],
  [
    "movies only",
    setupRenaming({ renamerActive: true, renameMoviesTurnedOff: true }),
    "Cove turned off Rename Movies in Whisparr, so that only Renamer names files.",
  ],
])("with Renamer on, the notice names what Cove turned off: %s", async (_, setup, turnedOff) => {
  await openPage(setup);

  const notice = screen.getByRole("region", { name: "Renamer names your files" });
  expect([...notice.querySelectorAll("p")].map((line) => line.textContent)).toEqual([
    turnedOff,
    "A new download keeps its release name until Renamer renames it.",
  ]);
  expect(buttonsIn(notice)).toEqual(["Dismiss"]);
  expect(
    screen
      .getAllByRole("heading", { level: 3 })
      .slice(0, 2)
      .map((heading) => heading.textContent),
  ).toEqual(["Renamer names your files", "Whisparr Sync is set up"]);
});

test("with Renamer off, the notice offers to turn Whisparr's renaming back on", async () => {
  await openPage(RENAMER_OFF);

  const notice = screen.getByRole("region", { name: "Renamer is off" });
  expect(
    within(notice).getByText(
      "Cove turned off Whisparr's file renaming while Renamer was on. Turn it back on to give new downloads Whisparr's names.",
    ),
  ).not.toBeNull();
  expect(buttonsIn(notice)).toEqual(["Leave it off", "Turn on Whisparr's renaming"]);
});

test.each([
  ["it was dismissed", { renamerActive: true, renameScenesTurnedOff: true, acknowledged: true }],
  ["Cove turned nothing off", { renamerActive: true }],
  [
    "Renamer is off and only the folder setting was turned off",
    { renamerActive: false, renameFoldersTurnedOff: true },
  ],
  ["Cove cannot tell whether Renamer is on", { renamerActive: null, renameScenesTurnedOff: true }],
])("no notice stands where %s", async (_, renaming) => {
  await openPage(setupRenaming(renaming));

  expect(screen.queryByRole("region", { name: /^Renamer / })).toBeNull();
});

test.each([
  {
    setup: RENAMER_ON,
    button: "Dismiss",
    action: "acknowledge",
    after: { ...RENAMER_ON.renaming, acknowledged: true },
    says: "Notice dismissed.",
  },
  {
    setup: RENAMER_OFF,
    button: "Leave it off",
    action: "leaveOff",
    after: NOTHING,
    says: "Whisparr's file renaming stays off.",
  },
  {
    setup: RENAMER_OFF,
    button: "Turn on Whisparr's renaming",
    action: "turnBackOn",
    after: NOTHING,
    says: "Whisparr's file renaming is on again.",
  },
])(
  "$button takes the notice away, moves focus to what came of it and reads the setup again",
  async ({ setup, button, action, after, says }) => {
    const user = await openPage(setup);
    answerAction("done", after);

    await user.click(screen.getByRole("button", { name: button }));

    await waitFor(() => {
      expect(screen.queryByRole("region", { name: /^Renamer / })).toBeNull();
    });
    expect(callsTo("POST", "setup/renaming").map((call) => call.body)).toEqual([{ action }]);
    expect(callsTo("GET", "setup")).toHaveLength(2);
    await waitFor(() => {
      expect(document.activeElement?.textContent).toBe(says);
    });
  },
);

test.each([
  ["notAnswered", "Cove could not reach Whisparr. Check that Whisparr is running."],
  [
    "refused",
    "Whisparr refused the change. Nothing was changed. The reason is in Whisparr's System → Log Files (opens in a new tab).",
  ],
] as const)("a change that came to %s says so and keeps the offer", async (outcome, sentence) => {
  const user = await openPage(RENAMER_OFF);
  answerAction(outcome, RENAMER_OFF.renaming);

  await user.click(screen.getByRole("button", { name: "Turn on Whisparr's renaming" }));

  await waitFor(() => {
    expect(screen.getAllByRole("status").map((line) => line.textContent)).toContain(sentence);
  });
  expect(screen.getByRole("region", { name: "Renamer is off" })).not.toBeNull();
});

test("a decision another window already made is not reported as this one's", async () => {
  const user = await openPage(RENAMER_OFF);
  answerAction("nothingTurnedOff", NOTHING);

  await user.click(screen.getByRole("button", { name: "Turn on Whisparr's renaming" }));

  expect(
    await screen.findByText(
      "This was already decided in another window, so nothing was changed. Whisparr's settings show if its file renaming is on.",
    ),
  ).not.toBeNull();
  expect(screen.queryByText("Whisparr's file renaming is on again.")).toBeNull();
});

test("an offer made before Renamer was turned on again gives way to what holds now", async () => {
  const user = await openPage(RENAMER_OFF);
  answerAction("renamerActive", RENAMER_ON.renaming);

  await user.click(screen.getByRole("button", { name: "Leave it off" }));

  expect(
    await screen.findByText("Renamer is on again, so Whisparr's file renaming stays off."),
  ).not.toBeNull();
  expect(screen.getByRole("region", { name: "Renamer names your files" })).not.toBeNull();
});

test.each([
  [500, "Cove could not finish the change. Nothing was changed. Try again."],
  [403, "Your Cove account cannot change Whisparr. It needs permission to configure extensions."],
])("a request Cove answered %i says so and keeps the notice", async (status, sentence) => {
  const user = await openPage(RENAMER_ON);
  onRoute("POST", "setup/renaming", () => jsonResponse({}, status));

  await user.click(screen.getByRole("button", { name: "Dismiss" }));

  expect(await screen.findByText(sentence)).not.toBeNull();
  expect(screen.getByRole("region", { name: "Renamer names your files" })).not.toBeNull();
});

test("while Whisparr is not reached, turning its renaming on is unavailable and leaving it off is not", async () => {
  await openPage(
    {
      ...setupFailing({
        kind: "connection",
        subject: null,
        reason: "unreachable",
        agreement: null,
      }),
      renaming: RENAMER_OFF.renaming,
    },
    "Set up Whisparr Sync",
  );

  const notice = await screen.findByRole("region", { name: "Renamer is off" });
  expect(
    within(notice)
      .getAllByRole("button")
      .map((button) => [button.getAttribute("aria-label"), button.getAttribute("aria-disabled")]),
  ).toEqual([
    [null, null],
    [
      "Turn on Whisparr's renaming. Unavailable until the Whisparr connection check passes.",
      "true",
    ],
  ]);
});

test.each([
  ["Renamer names your files", RENAMER_ON],
  ["Renamer is off", RENAMER_OFF],
])("an account that cannot configure reads %s with no button", async (title, setup) => {
  onRoute("GET", "access", { canChangeWhisparr: false, canOpenSettings: true });
  await openPage(setup);

  await waitFor(() => {
    expect(buttonsIn(screen.getByRole("region", { name: title }))).toEqual([]);
  });
});
