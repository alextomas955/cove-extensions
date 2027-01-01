// @vitest-environment jsdom
import { beforeEach, expect, test } from "vitest";
import { act, render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { callsTo, errorAnswer, neverAnswers, onRoute } from "../../common/lib/testHost";
import { createTestQueryClient, withQueryClient } from "@cove-extensions/ui-shared/testQueryClient";
import {
  HEALTHY,
  permissionDenial,
  SETUP_READY,
  WHISPARR_VERSION,
} from "../../common/lib/testAnswers";
import type { SetupCheckItem, SetupCheckView, SetupSettingResult } from "../../wire";
import { Status, RENAMING_ON, check, UNREACHABLE, reading } from "./testSetupStatusCard";

beforeEach(() => onRoute("GET", "whisparr-health", HEALTHY));

const BY_HAND = {
  renameFolders:
    'Select "Show Advanced" and turn off "Automatically Rename Folders and Files" in Whisparr\'s Settings → Media Management (opens in a new tab). It moves your files to other folders.',
  sceneFolders:
    'Set "Scene Folder Format" in Whisparr\'s Settings → Media Management (opens in a new tab) to one folder per studio, for example "scenes/{Studio CleanTitle}". Otherwise, if you delete a scene and its files in Whisparr, your other videos in its folder are deleted too. If Whisparr refuses the change, add {Release Date} to "Standard Scene Format". Whisparr shows that setting only while "Rename Scenes" is on.',
  titleSearch:
    'Whisparr does not search by title. If your searches find nothing, select "Show Advanced" and turn on "Search Title Only" in Whisparr\'s Settings → Indexers (opens in a new tab).',
};

const SETTINGS_LEFT = [
  {
    setting: "renameFolders",
    failing: check("renaming", "failed", "renameFoldersOn"),
    button: "Turn it off",
    says: 'Cove turned off "Automatically Rename Folders and Files" in Whisparr.',
  },
  {
    setting: "sceneFolders",
    failing: check("sceneFolders", "failed", "sceneFoldersNotShared"),
    button: "Use one folder per studio",
    says: 'Cove set "Scene Folder Format" in Whisparr to one folder per studio. If "Standard Scene Format" had no date and no scene ID, Cove added the date to it.',
  },
] as const;

const leaving = (failing: SetupCheckItem) =>
  reading(check("connection", "passed"), check("callback", "passed"), failing);

test.each(SETTINGS_LEFT)(
  "$button changes $setting in Whisparr, reads the setup again and moves focus to what came of it",
  async ({ setting, failing, button, says }) => {
    const user = userEvent.setup();
    onRoute("GET", "setup", leaving(failing));
    onRoute("POST", "setup/setting", (): SetupSettingResult => {
      onRoute("GET", "setup", SETUP_READY);
      return { outcome: "done" };
    });
    render(withQueryClient(<Status />));

    await user.click(await screen.findByRole("button", { name: button }));

    expect(
      await screen.findByRole("heading", { name: `Connected to Whisparr ${WHISPARR_VERSION}` }),
    ).toBeTruthy();
    expect(callsTo("POST", "setup/setting").map((call) => call.body)).toEqual([{ setting }]);
    await waitFor(() => expect(document.activeElement?.textContent).toBe(says));
  },
);

test.each(SETTINGS_LEFT)(
  "a Whisparr that refuses the $setting change gets the steps to do it by hand",
  async ({ setting, failing, button }) => {
    const user = userEvent.setup();
    onRoute("GET", "setup", leaving(failing));
    onRoute("POST", "setup/setting", { outcome: "refused" });
    render(withQueryClient(<Status />));

    await user.click(await screen.findByRole("button", { name: button }));

    const step = screen.getByRole("listitem", { current: "step" });
    await waitFor(() =>
      expect(step.textContent).toContain(
        `${BY_HAND[setting]}${button}Whisparr refused the change. Nothing was changed.`,
      ),
    );
  },
);

test.each([
  {
    named: "Whisparr does not answer",
    answer: { outcome: "notAnswered" },
    says: "Cove could not reach Whisparr. Check that Whisparr is running.",
  },
  {
    named: "Cove fails",
    answer: errorAnswer(500),
    says: "Cove could not finish the change. Try again.",
  },
] as const)("where $named, the button stays and the check says why", async ({ answer, says }) => {
  const user = userEvent.setup();
  onRoute("GET", "setup", RENAMING_ON);
  onRoute("POST", "setup/setting", answer);
  render(withQueryClient(<Status />));

  await user.click(await screen.findByRole("button", { name: "Turn it off" }));

  expect(await screen.findByText(says)).toBeTruthy();
  expect(screen.getByRole("button", { name: "Turn it off" })).toBeTruthy();
});

test("what came of a change is said in the check it was made for alone", async () => {
  const user = userEvent.setup();
  onRoute(
    "GET",
    "setup",
    reading(
      check("connection", "passed"),
      check("callback", "passed"),
      ...SETTINGS_LEFT.map(({ failing }) => failing),
    ),
  );
  onRoute("POST", "setup/setting", { outcome: "notAnswered" });
  render(withQueryClient(<Status />));

  await user.click(await screen.findByRole("button", { name: "Use one folder per studio" }));

  const said = await screen.findByText(
    "Cove could not reach Whisparr. Check that Whisparr is running.",
  );
  expect(said.closest("li")?.textContent).toContain("Scene folders");
});

test("why a change was not made stays through later readings, until the check changes", async () => {
  const user = userEvent.setup();
  const client = createTestQueryClient();
  const takeReading = async (view: SetupCheckView, checkedAtUtc: string) => {
    onRoute("GET", "setup", { ...view, checkedAtUtc });
    await act(() => client.invalidateQueries());
    await screen.findByText(checkedAtUtc);
  };
  onRoute("GET", "setup", RENAMING_ON);
  onRoute("POST", "setup/setting", (): SetupSettingResult => {
    onRoute("GET", "setup", UNREACHABLE);
    return { outcome: "notAnswered" };
  });
  render(withQueryClient(<Status />, client));
  await user.click(await screen.findByRole("button", { name: "Turn it off" }));
  const why = "Cove could not reach Whisparr. Check that Whisparr is running.";
  await screen.findByText(why);

  await takeReading(UNREACHABLE, "2026-12-01T08:59:30Z");
  expect(screen.getByText(why)).toBeTruthy();

  await takeReading(RENAMING_ON, "2026-12-01T08:59:40Z");
  expect(screen.queryByText(why)).toBeNull();
  expect(screen.getByRole("button", { name: "Turn it off" })).toBeTruthy();

  // Whisparr stopping a second time is not about the change.
  await takeReading(UNREACHABLE, "2026-12-01T08:59:50Z");
  expect(screen.queryByText(why)).toBeNull();
});

// Cove's own client retries a failed read once.
test("a setup reading refused after a change is not asked for a second time", async () => {
  const user = userEvent.setup();
  const client = createTestQueryClient();
  client.setDefaultOptions({ queries: { retry: 1, retryDelay: 0 } });
  const change = Promise.withResolvers<SetupSettingResult>();
  onRoute("GET", "setup", RENAMING_ON);
  onRoute("POST", "setup/setting", () => change.promise);
  render(withQueryClient(<Status />, client));
  await user.click(await screen.findByRole("button", { name: "Turn it off" }));
  await screen.findByRole("button", { name: /^Turn it off\. / });

  onRoute("GET", "setup", errorAnswer(403, permissionDenial("videos.read")));
  change.resolve({ outcome: "done" });

  await waitFor(() => expect(screen.queryByRole("button", { name: /^Turn it off/ })).toBeNull());
  expect(callsTo("GET", "setup")).toHaveLength(2);
});

test("why a change was not made goes once the button is pressed again", async () => {
  const user = userEvent.setup();
  onRoute("GET", "setup", RENAMING_ON);
  onRoute("POST", "setup/setting", { outcome: "notAnswered" });
  render(withQueryClient(<Status />));
  const button = await screen.findByRole("button", { name: "Turn it off" });
  await user.click(button);
  await screen.findByText(/^Cove could not reach Whisparr/);

  onRoute("POST", "setup/setting", neverAnswers);
  await user.click(button);

  expect(screen.queryByText(/^Cove could not reach Whisparr/)).toBeNull();
});

test("a Whisparr that stopped sends the card back to connecting, and focus goes to why", async () => {
  const user = userEvent.setup();
  onRoute("GET", "setup", RENAMING_ON);
  onRoute("POST", "setup/setting", (): SetupSettingResult => {
    onRoute("GET", "setup", UNREACHABLE);
    return { outcome: "notAnswered" };
  });
  render(withQueryClient(<Status />));

  await user.click(await screen.findByRole("button", { name: "Turn it off" }));

  await waitFor(() =>
    expect(document.activeElement?.textContent).toBe(
      "Cove could not reach Whisparr. Check that Whisparr is running.",
    ),
  );
  expect(screen.queryByRole("button", { name: "Turn it off" })).toBeNull();
});

// A new Whisparr has this search off, so the note is not marked as a warning.
const TITLES_NOT_SEARCHED: SetupCheckView = {
  ...SETUP_READY,
  items: [
    check("connection", "passed"),
    check("callback", "passed"),
    check("titleSearch", "warning", "titleSearchOff"),
  ],
};

const noted = () => screen.getAllByRole("list")[0].textContent;

test("a ready setup says that Whisparr does not search by title, and its button turns that search on", async () => {
  const user = userEvent.setup();
  onRoute("GET", "setup", TITLES_NOT_SEARCHED);
  onRoute("POST", "setup/setting", (): SetupSettingResult => {
    onRoute("GET", "setup", SETUP_READY);
    return { outcome: "done" };
  });
  render(withQueryClient(<Status />));

  const button = await screen.findByRole("button", { name: "Search by title too" });
  expect(noted()).toBe(
    "Title search" +
      'Whisparr does not search by title. If your searches find nothing, turn on "Search Title Only". It sends each indexer one more search per scene, and the other searches do not change.' +
      "Search by title too",
  );
  expect(callsTo("POST", "setup/setting")).toEqual([]);

  await user.click(button);

  await waitFor(() =>
    expect(document.activeElement?.textContent).toBe(
      'Cove turned on "Search Title Only" in Whisparr.',
    ),
  );
  expect(callsTo("POST", "setup/setting").map((call) => call.body)).toEqual([
    { setting: "titleSearch" },
  ]);
  expect(screen.queryByRole("button", { name: "Search by title too" })).toBeNull();
});

test("a Whisparr that refuses the search by title gets the steps to turn it on by hand", async () => {
  const user = userEvent.setup();
  onRoute("GET", "setup", TITLES_NOT_SEARCHED);
  onRoute("POST", "setup/setting", { outcome: "refused" });
  render(withQueryClient(<Status />));

  await user.click(await screen.findByRole("button", { name: "Search by title too" }));

  await waitFor(() =>
    expect(noted()).toBe(
      `Title search${BY_HAND.titleSearch}Search by title tooWhisparr refused the change. Nothing was changed. The reason is in Whisparr's System → Log Files (opens in a new tab).`,
    ),
  );
});

test("a search by title that Cove cannot read after a lost answer is not said to be on", async () => {
  const user = userEvent.setup();
  onRoute("GET", "setup", TITLES_NOT_SEARCHED);
  onRoute("POST", "setup/setting", (): SetupSettingResult => {
    onRoute("GET", "setup", {
      ...SETUP_READY,
      items: [
        check("connection", "passed"),
        check("titleSearch", "warning", "titleSearchUnreadable"),
      ],
    });
    return { outcome: "notAnswered" };
  });
  render(withQueryClient(<Status />));

  await user.click(await screen.findByRole("button", { name: "Search by title too" }));

  expect(
    await screen.findByText("Cove could not reach Whisparr. Check that Whisparr is running."),
  ).toBeTruthy();
  expect(noted()).toBe(
    "WarningTitle searchCove could not read whether Whisparr searches by title.",
  );
});

test("an account that cannot configure extensions reads how to search by title and gets no button", async () => {
  onRoute("GET", "access", {
    canChangeWhisparr: true,
    canConfigure: false,
    canOpenSettings: true,
    canEditVideos: true,
  });
  onRoute("GET", "setup", TITLES_NOT_SEARCHED);
  render(withQueryClient(<Status />));

  await waitFor(() => expect(noted()).toBe(`Title search${BY_HAND.titleSearch}`));
  expect(screen.getByRole<HTMLAnchorElement>("link", { name: /Settings → Indexers/ }).href).toBe(
    "http://localhost:6969/settings/indexers",
  );
  expect(screen.queryByRole("button", { name: "Search by title too" })).toBeNull();
});

// The check still warns while Whisparr names files beside Renamer, which is another setting.
test.each([
  ["passes", check("renaming", "passed")],
  ["only warns", check("renaming", "warning", "renamingOn")],
])(
  "a change whose answer was lost is reported as made once its check %s",
  async (_named, renaming) => {
    const user = userEvent.setup();
    onRoute("GET", "setup", RENAMING_ON);
    onRoute("POST", "setup/setting", () => {
      onRoute("GET", "setup", {
        ...SETUP_READY,
        items: [check("connection", "passed"), renaming],
      });
      return errorAnswer(502, "<html>Bad Gateway</html>");
    });
    render(withQueryClient(<Status />));

    await user.click(await screen.findByRole("button", { name: "Turn it off" }));

    expect(
      await screen.findByText(
        'Cove turned off "Automatically Rename Folders and Files" in Whisparr.',
      ),
    ).toBeTruthy();
    expect(screen.queryByText(/could not finish the change/)).toBeNull();
  },
);

// The browser reads the setup again when the user comes back from Whisparr's own page.
test("a refused change keeps its steps through a later reading, until the check passes", async () => {
  const user = userEvent.setup();
  const client = createTestQueryClient();
  onRoute("GET", "setup", RENAMING_ON);
  onRoute("POST", "setup/setting", { outcome: "refused" });
  render(withQueryClient(<Status />, client));
  await user.click(await screen.findByRole("button", { name: "Turn it off" }));
  await screen.findByText(/Whisparr refused the change/);

  const later = { ...RENAMING_ON, checkedAtUtc: "2026-12-01T08:59:30Z" };
  onRoute("GET", "setup", later);
  await act(() => client.invalidateQueries());
  expect(callsTo("GET", "setup")).toHaveLength(3);
  expect(screen.getByRole("listitem", { current: "step" }).textContent).toContain(
    BY_HAND.renameFolders,
  );

  onRoute("GET", "setup", {
    ...SETUP_READY,
    checkedAtUtc: "2026-12-01T08:59:50Z",
    items: [check("connection", "passed"), check("renaming", "passed")],
  });
  await act(() => client.invalidateQueries());
  await screen.findByRole("heading", { name: `Connected to Whisparr ${WHISPARR_VERSION}` });
  expect(screen.queryByText(/refused the change|Cove turned off/)).toBeNull();
});

test("what came of a change goes once the checks run again", async () => {
  const user = userEvent.setup();
  onRoute("GET", "setup", RENAMING_ON);
  onRoute("POST", "setup/setting", { outcome: "refused" });
  onRoute("POST", "setup/check", { ...RENAMING_ON, checkedAtUtc: "2026-12-01T08:59:30Z" });
  render(withQueryClient(<Status />));
  await user.click(await screen.findByRole("button", { name: "Turn it off" }));
  await screen.findByText(/Whisparr refused the change/);

  await user.click(screen.getByRole("button", { name: "Check again" }));

  await waitFor(() => expect(screen.queryByText(/Whisparr refused the change/)).toBeNull());
  expect(screen.getByRole("button", { name: "Turn it off" })).toBeTruthy();
});

test("a change waits while the checks run again, because their answer replaces the one it reads", async () => {
  const user = userEvent.setup();
  onRoute("GET", "setup", RENAMING_ON);
  onRoute("POST", "setup/check", neverAnswers);
  render(withQueryClient(<Status />));

  await user.click(await screen.findByRole("button", { name: "Check again" }));
  await user.click(await screen.findByRole("button", { name: /^Turn it off\. / }));

  expect(callsTo("POST", "setup/setting")).toEqual([]);
});

test("an account that cannot configure extensions gets the steps to do it by hand and no button", async () => {
  onRoute("GET", "access", {
    canChangeWhisparr: true,
    canConfigure: false,
    canOpenSettings: true,
    canEditVideos: true,
  });
  onRoute("GET", "setup", RENAMING_ON);
  render(withQueryClient(<Status />));

  await waitFor(() =>
    expect(screen.getByRole("listitem", { current: "step" }).textContent).toContain(
      BY_HAND.renameFolders,
    ),
  );
  expect(screen.queryByRole("button", { name: "Turn it off" })).toBeNull();
});
