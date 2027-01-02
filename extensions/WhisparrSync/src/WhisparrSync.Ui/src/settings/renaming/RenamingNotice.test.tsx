// @vitest-environment jsdom
import { beforeEach, expect, test } from "vitest";
import { render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { callsTo, errorAnswer, onRoute } from "../../common/lib/testHost";
import { withQueryClient } from "@cove-extensions/ui-shared/testQueryClient";
import {
  FULL_ACCESS,
  permissionDenial,
  setupFailing,
  setupRenaming,
  WHISPARR_VERSION,
} from "../../common/lib/testAnswers";
import { answerSettingsPage, answerSetup } from "../../common/lib/testSetup";
import type { RenamingActionOutcome, SetupCheckView, WhisparrRenamingView } from "../../wire";
import { WhisparrSyncPage } from "../WhisparrSyncPage";

beforeEach(() => {
  answerSettingsPage();
  onRoute("GET", "access", FULL_ACCESS);
});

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

async function openPage(setup: SetupCheckView, card = `Connected to Whisparr ${WHISPARR_VERSION}`) {
  answerSetup(setup);
  render(withQueryClient(<WhisparrSyncPage />));
  await screen.findByRole("heading", { name: card });
  return userEvent.setup();
}

const buttonsIn = (notice: HTMLElement) =>
  within(notice)
    .queryAllByRole("button")
    .map((button) => button.textContent);

function answerAction(outcome: RenamingActionOutcome, renaming: WhisparrRenamingView) {
  onRoute("POST", "setup/renaming", () => {
    answerSetup(setupRenaming(renaming));
    return { outcome, renaming };
  });
}

test.each([
  [
    "every setting",
    setupRenaming({ ...RENAMER_ON.renaming, renameFoldersTurnedOff: true }),
    '"Rename Scenes", "Rename Movies" and "Automatically Rename Folders and Files" are off in Whisparr, so only Renamer names your files.',
  ],
  [
    "folders only",
    setupRenaming({ renamerActive: true, renameFoldersTurnedOff: true }),
    '"Automatically Rename Folders and Files" is off in Whisparr, so only Renamer names your files.',
  ],
  [
    "scenes only",
    setupRenaming({ renamerActive: true, renameScenesTurnedOff: true }),
    '"Rename Scenes" is off in Whisparr, so only Renamer names your files.',
  ],
  [
    "movies only",
    setupRenaming({ renamerActive: true, renameMoviesTurnedOff: true }),
    '"Rename Movies" is off in Whisparr, so only Renamer names your files.',
  ],
])("with Renamer on, the notice names what Cove turned off: %s", async (_, setup, turnedOff) => {
  await openPage(setup);

  const notice = screen.getByRole("region", { name: "Cove turned off Whisparr's file renaming" });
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
  ).toEqual([
    "Cove turned off Whisparr's file renaming",
    `Connected to Whisparr ${WHISPARR_VERSION}`,
  ]);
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
])("no notice stands where %s", async (_, renaming) => {
  await openPage(setupRenaming(renaming));

  expect(screen.queryByRole("region", { name: /^Renamer is off|file renaming$/ })).toBeNull();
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

    await waitFor(() =>
      expect(screen.queryByRole("region", { name: /^Renamer is off|file renaming$/ })).toBeNull(),
    );
    expect(callsTo("POST", "setup/renaming").map((call) => call.body)).toEqual([{ action }]);
    expect(callsTo("GET", "setup")).toHaveLength(2);
    await waitFor(() => expect(document.activeElement?.textContent).toBe(says));
  },
);

test.each([
  ["notAnswered", "Cove could not reach Whisparr. Check that Whisparr is running."],
  [
    "refused",
    "Whisparr refused the change, so nothing was changed. The reason is in Whisparr's System → Log Files (opens in a new tab).",
  ],
] as const)("a change that came to %s says so and keeps the offer", async (outcome, sentence) => {
  const user = await openPage(RENAMER_OFF);
  answerAction(outcome, RENAMER_OFF.renaming);

  await user.click(screen.getByRole("button", { name: "Turn on Whisparr's renaming" }));

  await waitFor(() =>
    expect(screen.getAllByRole("status").map((line) => line.textContent)).toContain(sentence),
  );
  expect(screen.getByRole("region", { name: "Renamer is off" })).not.toBeNull();
});

test("a decision another window already made is not reported as this one's", async () => {
  const user = await openPage(RENAMER_OFF);
  answerAction("nothingTurnedOff", NOTHING);

  await user.click(screen.getByRole("button", { name: "Turn on Whisparr's renaming" }));

  await waitFor(() =>
    expect(screen.getAllByRole("status").map((line) => line.textContent)).toContain(
      "This was already decided in another window or in Whisparr, so nothing was changed. To see if file renaming is on, look in Whisparr's Settings → Media Management (opens in a new tab).",
    ),
  );
  expect(screen.queryByText("Whisparr's file renaming is on again.")).toBeNull();
});

test("an offer made before Renamer was turned on again gives way to what holds now", async () => {
  const user = await openPage(RENAMER_OFF);
  answerAction("renamerActive", RENAMER_ON.renaming);

  await user.click(screen.getByRole("button", { name: "Leave it off" }));

  expect(
    await screen.findByText("Renamer is on again, so Whisparr's file renaming stays off."),
  ).not.toBeNull();
  expect(
    screen.getByRole("region", { name: "Cove turned off Whisparr's file renaming" }),
  ).not.toBeNull();
});

test("a dismissed notice that gives way to a later offer says nothing under it", async () => {
  const user = await openPage(RENAMER_ON);
  answerAction("done", { ...RENAMER_OFF.renaming, acknowledged: true });

  await user.click(screen.getByRole("button", { name: "Dismiss" }));

  expect(await screen.findByRole("region", { name: "Renamer is off" })).not.toBeNull();
  expect(screen.queryByText("Notice dismissed.")).toBeNull();
});

test.each([
  ["500", errorAnswer(500), "Cove could not finish the change. Try again."],
  [
    "403",
    errorAnswer(403, permissionDenial("extensions.configure")),
    "You need permission to configure extensions to do this.",
  ],
])("a request Cove answered %s says so and keeps the notice", async (_, answer, sentence) => {
  const user = await openPage(RENAMER_ON);
  onRoute("POST", "setup/renaming", answer);

  await user.click(screen.getByRole("button", { name: "Dismiss" }));

  expect(await screen.findByText(sentence)).not.toBeNull();
  expect(
    screen.getByRole("region", { name: "Cove turned off Whisparr's file renaming" }),
  ).not.toBeNull();
});

test("while Whisparr is not reached, turning its renaming on is unavailable and leaving it off is not", async () => {
  await openPage(
    {
      ...setupFailing({ kind: "connection", reason: "unreachable" }),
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
  ["Cove turned off Whisparr's file renaming", RENAMER_ON],
  ["Renamer is off", RENAMER_OFF],
])("an account that cannot configure reads %s with no button", async (title, setup) => {
  onRoute("GET", "access", {
    canChangeWhisparr: true,
    canConfigure: false,
    canOpenSettings: true,
    canEditVideos: true,
  });
  await openPage(setup);

  await waitFor(() => expect(buttonsIn(screen.getByRole("region", { name: title }))).toEqual([]));
});
