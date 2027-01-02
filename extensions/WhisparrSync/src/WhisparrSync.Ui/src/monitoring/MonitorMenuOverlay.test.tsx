// @vitest-environment jsdom
import { test, expect, vi, beforeEach, afterEach } from "vitest";
import { render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { errorAnswer, hostCalls, neverAnswers } from "../common/lib/testHost";
import { withQueryClient } from "@cove-extensions/ui-shared/testQueryClient";
import {
  monitoringRefused,
  monitoringView,
  permissionDenial,
  SETUP_READY,
  setupFailing,
} from "../common/lib/testAnswers";
import { answerSetupReadAgain, createSetupQueryClient } from "../common/lib/testSetup";
import { SCOPE_FUTURE_SCENES, TRY_AGAIN } from "../common/ui/copy";
import {
  answers,
  answerEntityRoutes,
  studio,
  control,
  drawn,
  answered,
  notices,
  askAgainPanel,
  noticeRegion,
  isUnavailable,
  posted,
  openMenu,
  NEEDS_USE,
} from "./testMonitorControl";
import { choicePanel } from "../common/ui/testChoicePanel";
import { WhisparrStudioActions } from "./EntityMonitorButton";

beforeEach(answerEntityRoutes);

afterEach(() => {
  vi.restoreAllMocks();
});

test("a failed read names no state, draws the outline logo, and its press offers to read again", async () => {
  const user = userEvent.setup();
  answers.read = () => Promise.reject(new Error("nothing answered"));

  render(studio(1));
  const button = await screen.findByRole<HTMLButtonElement>("button", {
    name: "Whisparr: Unknown",
  });

  expect(drawn()).toBe("outline");
  expect(isUnavailable(button)).toBe(false);

  await user.click(button);

  expect(notices()).toEqual(["Cove could not read this studio from Whisparr"]);
  expect(within(askAgainPanel()).getAllByRole("button")).toHaveLength(1);
  expect(posted()).toEqual([]);

  answerSetupReadAgain();
  answers.read = () => monitoringView();
  await user.click(screen.getByRole("button", { name: TRY_AGAIN }));

  expect(
    await screen.findByRole("menuitem", {
      name: (name) => name.startsWith(SCOPE_FUTURE_SCENES),
    }),
  ).toBeTruthy();
  // The first read is retried once, as Cove's client retries a failed read.
  expect(hostCalls.map((call) => `${call.method} ${call.route}`)).toEqual([
    "GET entity/studio/1/monitoring",
    "GET entity/studio/1/monitoring",
    "POST setup/read-again",
    "GET entity/studio/1/monitoring",
  ]);
});

// Reading again needs the same permission the refused read needed, so it would be refused too.
test("a read refused for want of the Videos view permission says so and offers nothing to press", async () => {
  const user = userEvent.setup();
  answers.read = () => errorAnswer(403, permissionDenial("videos.read"));

  render(studio(1));
  await user.click(await screen.findByRole("button", { name: "Whisparr: Unknown" }));

  expect(notices()).toEqual(["You need the Videos view permission to see the Whisparr status."]);
  expect(
    within(screen.getByRole("menu"))
      .getAllByRole("menuitem")
      .map((row) => row.textContent),
  ).toEqual(["Close"]);
});

// A 390px phone, with the control's right edge 128px from the window's. Anchored to that edge, the
// 288px menu would start off screen.
test("on a narrow window the menu starts inside the window's left edge", async () => {
  const user = userEvent.setup();
  vi.spyOn(window, "innerWidth", "get").mockReturnValue(390);
  vi.spyOn(HTMLElement.prototype, "getBoundingClientRect").mockReturnValue(
    new DOMRect(222, 100, 40, 40),
  );
  render(studio(1));
  await openMenu(user);

  expect(choicePanel().style.right).toBe("94px");
});

test("the menu of an entity Whisparr holds offers its Whisparr page as a link in a new tab", async () => {
  const user = userEvent.setup();
  answers.read = () =>
    monitoringView({ whisparrUrl: "http://whisparr:6969/studio/44e8ac11-9ed4-42e5-a9f4" });
  render(studio(42));
  await answered();

  await user.click(control());

  const link = within(screen.getByRole("menu")).getByRole("menuitem", { name: "Open in Whisparr" });
  expect(link.tagName).toBe("A");
  expect(link.getAttribute("href")).toBe("http://whisparr:6969/studio/44e8ac11-9ed4-42e5-a9f4");
  expect(link.getAttribute("target")).toBe("_blank");
  expect(link.getAttribute("rel")).toBe("noreferrer");
});

test("the menu ends with the link and Unmonitor, and a line sets each group apart", async () => {
  const user = userEvent.setup();
  answers.read = () =>
    monitoringView({
      monitored: true,
      searchName: "",
      whisparrUrl: "http://whisparr:6969/studio/44e8ac11-9ed4-42e5-a9f4",
    });
  render(studio(42));
  await openMenu(user);

  const entries = [...screen.getByRole("menu").children].map((entry) =>
    entry.tagName === "HR" ? "" : (entry.getAttribute("aria-label") ?? entry.textContent),
  );
  expect(entries).toEqual([
    "Monitor new releases",
    "Monitor all scenes",
    "",
    "Sync my scenes",
    "Search all monitored",
    "",
    "Quality profile",
    "Search name",
    "",
    "Open in Whisparr",
    "",
    "Unmonitor",
  ]);
});

test("choosing Open in Whisparr closes the menu", async () => {
  const user = userEvent.setup();
  answers.read = () =>
    monitoringView({ whisparrUrl: "http://whisparr:6969/studio/44e8ac11-9ed4-42e5-a9f4" });
  render(studio(42));
  await answered();
  await user.click(control());

  await user.click(screen.getByRole("menuitem", { name: "Open in Whisparr" }));

  expect(screen.queryByRole("menu")).toBeNull();
  expect(control().getAttribute("aria-expanded")).toBe("false");
});

test("the menu of an entity Whisparr does not hold offers no Whisparr page", async () => {
  const user = userEvent.setup();
  answers.read = () => monitoringView({ present: false, whisparrUrl: null });
  render(studio(42));
  await answered();

  await user.click(control());

  expect(
    within(screen.getByRole("menu")).queryByRole("menuitem", { name: "Open in Whisparr" }),
  ).toBeNull();
});

test("the menu states what Whisparr has beside its heading", async () => {
  const user = userEvent.setup();
  render(studio(1));
  await openMenu(user);

  expect(screen.getByRole("menu").parentElement?.firstElementChild?.textContent).toBe(
    "WhisparrUnmonitored",
  );
});

test("a failed setup check disables every row and states the reason above them", async () => {
  const user = userEvent.setup();
  const failing = setupFailing({ kind: "sceneFolders", reason: "sceneFoldersNotShared" });
  answers.read = () => monitoringView({ monitored: true });
  render(
    withQueryClient(<WhisparrStudioActions studio={{ id: 1 }} />, createSetupQueryClient(failing)),
  );
  await openMenu(user);

  const reason =
    "Whisparr Sync setup is not finished. Fix the Scene folders check in Settings → Extensions → Whisparr Sync.";
  const menu = within(screen.getByRole("menu"));
  const rows = [
    ...menu.getAllByRole<HTMLButtonElement>("menuitemradio"),
    ...menu.getAllByRole<HTMLButtonElement>("menuitem"),
  ];
  expect(rows.length).toBeGreaterThan(0);
  for (const row of rows) {
    expect(isUnavailable(row), row.textContent).toBe(true);
    expect(row.getAttribute("title"), row.textContent).toContain(reason);
  }
  expect(notices()).toEqual([reason]);
  expect(
    within(noticeRegion())
      .getByRole("link", { name: "Settings → Extensions → Whisparr Sync" })
      .getAttribute("href"),
  ).toBe("/settings/whisparr-sync");

  await user.click(rows[0]);
  expect(posted()).toEqual([]);
});

test.each([
  [true, 1],
  [false, 0],
])(
  "the menu links the settings path in a setup reason only for an account that can open settings (%s)",
  async (canOpenSettings, links) => {
    const user = userEvent.setup();
    const failing = setupFailing({ kind: "sceneFolders", reason: "sceneFoldersNotShared" });
    answers.read = () => monitoringView({ monitored: true });
    render(
      withQueryClient(
        <WhisparrStudioActions studio={{ id: 1 }} />,
        createSetupQueryClient(failing, {
          canChangeWhisparr: true,
          canConfigure: true,
          canOpenSettings,
          canEditVideos: true,
        }),
      ),
    );
    await openMenu(user);

    expect(notices()).toEqual([
      "Whisparr Sync setup is not finished. Fix the Scene folders check in Settings → Extensions → Whisparr Sync.",
    ]);
    expect(
      within(noticeRegion()).queryAllByRole("link", {
        name: "Settings → Extensions → Whisparr Sync",
      }),
    ).toHaveLength(links);
  },
);

function studioForReader(scope: "futureScenes" | "allScenes" | null) {
  answers.read = () => monitoringView({ monitored: scope !== null, scope });
  return withQueryClient(
    <WhisparrStudioActions studio={{ id: 1 }} />,
    createSetupQueryClient(SETUP_READY, {
      canChangeWhisparr: false,
      canConfigure: false,
      canOpenSettings: false,
      canEditVideos: false,
    }),
  );
}

test("an account that cannot use Whisparr Sync reads the scope and is offered no row", async () => {
  const user = userEvent.setup();
  render(studioForReader("futureScenes"));
  await openMenu(user);

  expect(screen.getByRole("term").textContent).toBe("Scope");
  expect(screen.getByRole("definition").textContent).toBe("New releases");
  expect(notices()).toEqual([NEEDS_USE]);
  expect(screen.queryAllByRole("menuitemradio")).toEqual([]);
  expect(screen.getAllByRole("menuitem").map((row) => row.textContent)).toEqual(["Close"]);
});

// Beneath the control the sentence would stand on the page before the user did anything.
test("a read answering that the instance declined states that in the panel only", async () => {
  const user = userEvent.setup();
  answers.read = () => monitoringRefused("instanceRefused");
  render(studio(1));
  await answered();

  expect(notices()).toEqual([]);
  expect(control().getAttribute("aria-label")).toBe("Whisparr: Unknown");

  await user.click(control());
  expect(notices()).toEqual([
    "Whisparr refused the request. The reason is in Whisparr's System → Log Files.",
  ]);
  expect(askAgainPanel().contains(noticeRegion())).toBe(true);
});

test("with nothing connected the control opens only the sentence that links to the settings tab", async () => {
  const user = userEvent.setup();
  answers.read = () => monitoringRefused("notConfigured");
  render(
    withQueryClient(
      <WhisparrStudioActions studio={{ id: 1 }} />,
      createSetupQueryClient(setupFailing({ kind: "connection", reason: "notConfigured" })),
    ),
  );
  await answered();

  await user.click(control());

  expect(control().getAttribute("aria-label")).toBe("Whisparr: Not connected");
  expect(notices()).toEqual([
    "Whisparr is not connected. Connect it in Settings → Extensions → Whisparr Sync.",
  ]);
  expect(
    screen
      .getByRole("link", { name: "Settings → Extensions → Whisparr Sync" })
      .getAttribute("href"),
  ).toBe("/settings/whisparr-sync");
  expect(
    within(screen.getByRole("menu"))
      .getAllByRole("menuitem")
      .map((row) => row.textContent),
  ).toEqual(["Close"]);
});

test("a read that found no usable ID states why, with nothing to choose", async () => {
  const user = userEvent.setup();
  answers.read = () => monitoringRefused("noIdentityInThisNamespace", "stashDb");
  render(studio(1));

  await user.click(await screen.findByRole("button", { name: "Whisparr: No usable ID" }));

  expect(notices()).toEqual([
    'This studio has no StashDB ID, so Whisparr cannot find it. Add the ID under "Remote IDs" in the studio\'s Edit dialog.',
  ]);
  expect(
    within(screen.getByRole("menu"))
      .getAllByRole("menuitem")
      .map((row) => row.textContent),
  ).toEqual(["Close"]);
});

test("Try again cannot be pressed twice while the read is on its way", async () => {
  const user = userEvent.setup();
  answers.read = () => monitoringRefused("didNotReachWhisparr");
  render(studio(1));
  await user.click(await screen.findByRole("button", { name: "Whisparr: Unknown" }));
  answerSetupReadAgain();
  answers.read = neverAnswers;

  await user.click(screen.getByRole("button", { name: TRY_AGAIN }));

  await waitFor(() =>
    expect(isUnavailable(within(askAgainPanel()).getByRole("button"))).toBe(true),
  );
});

test("a read that did not reach Whisparr states it and offers to read again", async () => {
  const user = userEvent.setup();
  answers.read = () => monitoringRefused("didNotReachWhisparr");
  render(studio(1));
  await user.click(await screen.findByRole("button", { name: "Whisparr: Unknown" }));

  expect(notices()).toEqual(["Cove could not reach Whisparr. Check that Whisparr is running."]);
  expect(within(askAgainPanel()).getAllByRole("button")).toHaveLength(1);

  answerSetupReadAgain();
  answers.read = () => monitoringView();
  await user.click(screen.getByRole("button", { name: TRY_AGAIN }));

  expect(
    await screen.findByRole("menuitem", {
      name: (name) => name.startsWith(SCOPE_FUTURE_SCENES),
    }),
  ).toBeTruthy();
  // While the server holds a setup reading that found Whisparr unreachable, it answers every read
  // from it and sends nothing to Whisparr.
  expect(hostCalls.map((call) => `${call.method} ${call.route}`)).toEqual([
    "GET entity/studio/1/monitoring",
    "POST setup/read-again",
    "GET entity/studio/1/monitoring",
  ]);
});
