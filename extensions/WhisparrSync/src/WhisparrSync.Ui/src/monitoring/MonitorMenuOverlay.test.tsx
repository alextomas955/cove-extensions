// @vitest-environment jsdom
import { test, expect, vi, beforeEach, afterEach } from "vitest";
import { cleanup, render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { errorAnswer, hostCalls } from "../common/lib/testHost";
import { withQueryClient } from "../common/lib/testQueryClient";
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
  glyphs,
  hasClass,
  answered,
  notices,
  askAgainPanel,
  noticeRegion,
  isUnavailable,
  posted,
  openMenu,
} from "./testMonitorControl";
import { WhisparrStudioActions } from "./EntityMonitorButton";

vi.mock("@cove/runtime/api", () => import("../common/lib/testHost"));

beforeEach(answerEntityRoutes);

afterEach(() => {
  cleanup();
  vi.useRealTimers();
  vi.restoreAllMocks();
});

test("a failed read names no state, draws the mark with no tick, and its press offers to read again", async () => {
  const user = userEvent.setup();
  answers.read = () => Promise.reject(new Error("nothing answered"));

  render(studio(1));
  const button = await screen.findByRole<HTMLButtonElement>("button", {
    name: "Whisparr: Unknown",
  });

  expect(glyphs()).toBe(1);
  expect(hasClass(button, "border-accent")).toBe(false);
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

  expect(notices()).toEqual([
    "Your Cove account cannot read Whisparr status. It needs the Videos view permission.",
  ]);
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

  expect(screen.getByRole("menu").parentElement?.style.right).toBe("94px");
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
  const failing = setupFailing({
    kind: "hardLinks",
    subject: null,
    reason: "hardLinksOff",
    agreement: null,
  });
  answers.read = () => monitoringView({ monitored: true });
  render(
    withQueryClient(<WhisparrStudioActions studio={{ id: 1 }} />, createSetupQueryClient(failing)),
  );
  await openMenu(user);

  // Copied from the copy table, so a sentence drawn from the wrong check reads differently.
  const reason =
    "Whisparr Sync setup is not finished. The Hard links check failed. Finish the setup in Settings → Extensions → Whisparr Sync.";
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
    const failing = setupFailing({
      kind: "hardLinks",
      subject: null,
      reason: "hardLinksOff",
      agreement: null,
    });
    answers.read = () => monitoringView({ monitored: true });
    render(
      withQueryClient(
        <WhisparrStudioActions studio={{ id: 1 }} />,
        createSetupQueryClient(failing, { canChangeWhisparr: true, canOpenSettings }),
      ),
    );
    await openMenu(user);

    expect(notices()).toEqual([
      "Whisparr Sync setup is not finished. The Hard links check failed. Finish the setup in Settings → Extensions → Whisparr Sync.",
    ]);
    expect(
      within(noticeRegion()).queryAllByRole("link", {
        name: "Settings → Extensions → Whisparr Sync",
      }),
    ).toHaveLength(links);
  },
);

const NEEDS_CONFIGURE =
  "Your Cove account cannot change Whisparr. It needs permission to configure extensions.";

function studioForReader(scope: "futureScenes" | "allScenes" | null) {
  answers.read = () => monitoringView({ monitored: scope !== null, scope });
  return withQueryClient(
    <WhisparrStudioActions studio={{ id: 1 }} />,
    createSetupQueryClient(SETUP_READY, { canChangeWhisparr: false, canOpenSettings: false }),
  );
}

test("an account that cannot configure extensions reads the scope and is offered no row", async () => {
  const user = userEvent.setup();
  render(studioForReader("futureScenes"));
  await openMenu(user);

  expect(screen.getByRole("term").textContent).toBe("Scope");
  expect(screen.getByRole("definition").textContent).toBe("New releases");
  expect(notices()).toEqual([NEEDS_CONFIGURE]);
  expect(screen.queryAllByRole("menuitemradio")).toEqual([]);
  expect(screen.getAllByRole("menuitem").map((row) => row.textContent)).toEqual(["Close"]);
});

// The menu is available, so nothing is stated in the control's own name. Beneath the control the
// sentence would stand on the page with no gesture behind it.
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
      createSetupQueryClient(
        setupFailing({
          kind: "connection",
          subject: null,
          reason: "notConfigured",
          agreement: null,
        }),
      ),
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

test.each([
  // Whisparr was never asked, so the control does not call its state unknown.
  [
    "found no ID from the instance's source",
    monitoringRefused("noIdentityInThisNamespace", "stashDb"),
    "Whisparr: No usable ID",
    'This studio has no StashDB ID. Whisparr finds studios only by StashDB ID. Add it under "Remote IDs" in the studio\'s Edit dialog.',
  ],
  [
    "found IDs that disagree",
    monitoringRefused("severalIdentitiesInThisNamespace", "stashDb"),
    "Whisparr: No usable ID",
    'This studio has more than one StashDB ID. Remove the wrong ones under "Remote IDs" in the studio\'s Edit dialog.',
  ],
])(
  "a read that %s is named %s, and its press states why with nothing to choose",
  async (_named, answer, name, sentence) => {
    const user = userEvent.setup();
    answers.read = () => answer;
    render(studio(1));

    const button = await screen.findByRole<HTMLButtonElement>("button", { name });
    expect(notices()).toEqual([]);

    await user.click(button);

    expect(notices()).toEqual([sentence]);
    expect(
      within(screen.getByRole("menu"))
        .getAllByRole("menuitem")
        .map((row) => row.textContent),
    ).toEqual(["Close"]);
  },
);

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
