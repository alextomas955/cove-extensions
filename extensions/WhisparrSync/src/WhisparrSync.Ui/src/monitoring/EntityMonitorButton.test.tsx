// @vitest-environment jsdom
import { test, expect, vi, beforeEach, afterEach } from "vitest";
import { act, render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { callsTo, errorAnswer, hostCalls, neverAnswers, onRoute } from "../common/lib/testHost";
import { withQueryClient } from "@cove-extensions/ui-shared/testQueryClient";
import {
  monitoringRefused,
  monitoringView,
  permissionDenial,
  SETUP_READY,
  setupFailing,
} from "../common/lib/testAnswers";
import { answerSetup, createSetupQueryClient } from "../common/lib/testSetup";
import {
  INSTANCE_OFFERS_NO_QUALITY_PROFILE,
  SCOPE_ALL_SCENES,
  SCOPE_FUTURE_SCENES,
  TRY_AGAIN,
  VERB_LABEL,
} from "../common/ui/copy";
import { ACTION_SEARCH_ALL_MONITORED } from "./monitoringCopy";
import { whisparrSyncGetMonitoringQueryKey, type EntityMonitoringView } from "../wire";
import {
  answers,
  answerEntityRoutes,
  studio,
  control,
  UNMONITOR,
  answered,
  notices,
  isUnavailable,
  confirm,
  posted,
  reads,
  openMenu,
  pressSync,
  NEEDS_USE,
  PAGES,
} from "./testMonitorControl";
import { WhisparrStudioActions } from "./EntityMonitorButton";

beforeEach(answerEntityRoutes);

const STOPPED = "Unmonitored. Scenes already monitored can still download.";

afterEach(() => {
  vi.restoreAllMocks();
});

// The payload is Cove's whole entity object. Asserted over everything sent, so any extra field
// fails.
test("nothing but the Cove id off the host object reaches the instance", async () => {
  const carried = { id: 42, stashId: "9f3c", tvdbId: 551, name: "Some Studio", foreignId: "abc" };
  render(withQueryClient(<WhisparrStudioActions studio={carried} />, createSetupQueryClient()));
  await answered();

  const leaked = Object.entries(carried)
    .filter(([field]) => field !== "id")
    .map(([, value]) => String(value))
    .filter((value) =>
      hostCalls.some(
        (one) => one.route.includes(value) || JSON.stringify(one.body ?? "").includes(value),
      ),
    );

  expect(leaked, "a host field other than the id reached the instance").toEqual([]);
  expect(hostCalls[0].route).toContain("/42/");
});

test("a press opens the menu and posts nothing, because monitoring lives in the menu", async () => {
  const user = userEvent.setup();
  render(studio(42));
  await answered();
  expect(screen.queryByRole("menu")).toBeNull();

  await user.click(control());

  expect(screen.getByRole("menu", { name: "Whisparr: Unmonitored" })).toBeTruthy();
  expect(control().getAttribute("aria-expanded")).toBe("true");
  expect(posted()).toEqual([]);
});

test.each([
  [SCOPE_FUTURE_SCENES, "futureScenes"],
  [SCOPE_ALL_SCENES, "allScenes"],
])(
  "standing by %s posts that scope, with no identifier of any kind, reads the state back and returns to the control",
  async (row, scope) => {
    const user = userEvent.setup();
    render(studio(42));
    await openMenu(user);

    await user.click(screen.getByRole("menuitem", { name: row }));
    await confirm(row, user);

    const [sent] = callsTo("POST", "entity/studio/42/monitor");
    expect(posted()).toEqual(["entity/studio/42/monitor"]);
    expect(sent.body).toEqual({ scope });
    expect(screen.queryByRole("dialog")).toBeNull();
    expect(screen.queryByRole("menu")).toBeNull();
    expect(document.activeElement).toBe(control());

    // The mount read, then one more after the action: Whisparr says what the entity now is.
    await waitFor(() => expect(reads()).toBe(2));
  },
);

test("Unmonitor keeps the menu open, with its result and the rows for the new state", async () => {
  const user = userEvent.setup();
  answers.read = () => monitoringView({ monitored: true, scope: "allScenes" });
  render(studio(1));
  await openMenu(user);
  answers.change = () => monitoringView();
  answers.read = () => monitoringView();

  await user.click(screen.getByRole("menuitem", { name: UNMONITOR }));

  expect(await screen.findByRole("menuitem", { name: SCOPE_ALL_SCENES })).toBeTruthy();
  expect(screen.queryByRole("menuitem", { name: UNMONITOR })).toBeNull();
  await waitFor(() =>
    expect(notices()).toEqual(["Unmonitored. Scenes already monitored can still download."]),
  );
});

test("pressing All Scenes again asks and sends it, so a job that stopped can be repeated", async () => {
  const user = userEvent.setup();
  answers.read = () => monitoringView({ monitored: true, scope: "allScenes" });
  render(studio(1));
  await openMenu(user);

  await user.click(screen.getByRole("menuitemradio", { name: SCOPE_ALL_SCENES, checked: true }));
  await confirm(SCOPE_ALL_SCENES, user);

  expect(posted()).toEqual(["entity/studio/1/monitor"]);
});

const PAUSED = { ...SETUP_READY, downloadsPaused: true };

/** The control on a page that has read the pause already. */
const pausedStudio = () =>
  withQueryClient(<WhisparrStudioActions studio={{ id: 42 }} />, createSetupQueryClient(PAUSED));

test("while downloads are paused, Search all monitored asks nothing first and says that nothing was searched", async () => {
  const user = userEvent.setup();
  answers.read = () => monitoringView({ monitored: true, scope: "allScenes" });
  answerSetup(PAUSED);
  render(pausedStudio());
  await openMenu(user);

  await user.click(screen.getByRole("menuitem", { name: ACTION_SEARCH_ALL_MONITORED }));

  await waitFor(() =>
    expect(notices()).toEqual([
      "Downloads are paused, so nothing was searched. Resume them in Settings → Extensions → Whisparr Sync.",
    ]),
  );
  expect(screen.queryByRole("dialog")).toBeNull();
  expect(posted()).toEqual([]);

  await openMenu(user);
  await user.click(screen.getByRole("menuitem", { name: UNMONITOR }));

  await waitFor(() => expect(posted()).toEqual(["entity/studio/42/unmonitor"]));
  expect(notices().join()).not.toContain("nothing was searched");
});

test("a dismissed Search that a pause held back brings back the line of the press before it, until that is dismissed too", async () => {
  const user = userEvent.setup();
  const heldBack = /^Downloads are paused, so nothing was searched\./;
  answers.read = () => monitoringView({ monitored: true, scope: "allScenes" });
  answers.change = () => monitoringView();
  answerSetup(PAUSED);
  render(pausedStudio());
  await openMenu(user);
  await user.click(screen.getByRole("menuitem", { name: UNMONITOR }));
  await waitFor(() => expect(notices()).toEqual([STOPPED]));

  const search = async () => {
    if (screen.queryByRole("menu") === null) await openMenu(user);
    await user.click(await screen.findByRole("menuitem", { name: ACTION_SEARCH_ALL_MONITORED }));
    await waitFor(() => expect(notices()).toEqual([expect.stringMatching(heldBack)]));
  };
  await search();
  await user.click(document.body);
  expect(notices()).toEqual([STOPPED]);
  await user.click(document.body);
  expect(notices()).toEqual([]);

  // The line that was dismissed does not come back with the next one.
  await search();
  await user.click(document.body);
  expect(notices()).toEqual([]);
});

test("a Search on a page that does not know that the pause is over is not sent, and the next one asks its question", async () => {
  const user = userEvent.setup();
  answers.read = () => monitoringView({ monitored: true, scope: "allScenes" });
  answerSetup(SETUP_READY);
  render(pausedStudio());
  await openMenu(user);
  await user.click(screen.getByRole("menuitem", { name: ACTION_SEARCH_ALL_MONITORED }));
  await waitFor(() =>
    expect(notices()).toEqual([
      expect.stringMatching(/^Downloads are paused, so nothing was searched\./),
    ]),
  );

  await openMenu(user);
  await user.click(screen.getByRole("menuitem", { name: ACTION_SEARCH_ALL_MONITORED }));

  await screen.findByRole("dialog", { name: ACTION_SEARCH_ALL_MONITORED });
  expect(notices()).toEqual([]);
  expect(posted()).toEqual([]);
});

test("a confirmed search that a pause met on its way says that nothing was searched", async () => {
  const user = userEvent.setup();
  answers.read = () => monitoringView({ monitored: true, scope: "allScenes" });
  answers.change = () => monitoringRefused("downloadsPaused");
  render(studio(42));
  await openMenu(user);

  await user.click(screen.getByRole("menuitem", { name: ACTION_SEARCH_ALL_MONITORED }));
  await screen.findByRole("dialog");
  await confirm(ACTION_SEARCH_ALL_MONITORED, user);

  await waitFor(() =>
    expect(notices()).toEqual([
      "Downloads are paused, so nothing was searched. Resume them in Settings → Extensions → Whisparr Sync.",
    ]),
  );
});

test("pressing New Releases while it is selected sends nothing and asks nothing", async () => {
  const user = userEvent.setup();
  answers.read = () => monitoringView({ monitored: true, scope: "futureScenes" });
  render(studio(1));
  await openMenu(user);

  await user.click(screen.getByRole("menuitemradio", { name: SCOPE_FUTURE_SCENES, checked: true }));

  expect(screen.queryByRole("dialog")).toBeNull();
  expect(posted()).toEqual([]);
  expect(notices()).toEqual([]);
});

test("an item already on its way is not pressable again", async () => {
  const user = userEvent.setup();
  answers.read = () => monitoringView({ monitored: true });
  answers.job = neverAnswers;
  render(studio(1));
  await openMenu(user);

  await user.click(screen.getByRole("menuitem", { name: VERB_LABEL.sync }));
  await user.click(control());

  const rows = [
    ...screen.getAllByRole("menuitemradio"),
    ...screen.getAllByRole("menuitem").filter((row) => row.tagName === "BUTTON"),
  ];
  expect(rows.every(isUnavailable)).toBe(true);
  await user.click(screen.getByRole("menuitem", { name: (name) => name.startsWith(UNMONITOR) }));

  expect(posted()).toHaveLength(1);
});

test("until the read after a change has answered, the menu states the result and no row can be pressed", async () => {
  const user = userEvent.setup();
  answers.read = () => monitoringView({ monitored: true, scope: "allScenes" });
  render(studio(1));
  await openMenu(user);
  let answerRead = (_view: EntityMonitoringView): void => undefined;
  answers.change = () => monitoringView();
  answers.read = () =>
    new Promise((resolve) => {
      answerRead = resolve;
    });

  await user.click(screen.getByRole("menuitem", { name: UNMONITOR }));
  await waitFor(() => expect(reads()).toBe(2));

  expect(notices()).toEqual(["Unmonitored. Scenes already monitored can still download."]);
  expect(screen.getAllByRole("menuitem").every(isUnavailable)).toBe(true);

  answerRead(monitoringView());
  await waitFor(() => expect(screen.getAllByRole("menuitem").some(isUnavailable)).toBe(false));
});

test("each verb posts its own route", async () => {
  const user = userEvent.setup();
  answers.read = () => monitoringView({ monitored: true });
  render(studio(1));
  await openMenu(user);

  await user.click(screen.getByRole("menuitemradio", { name: SCOPE_ALL_SCENES }));
  await user.click(
    within(screen.getByRole("dialog")).getByRole("button", { name: SCOPE_ALL_SCENES }),
  );
  expect(posted()).toEqual(["entity/studio/1/monitor"]);

  await openMenu(user);
  await user.click(await screen.findByRole("menuitem", { name: UNMONITOR }));
  expect(posted()).toEqual(["entity/studio/1/monitor", "entity/studio/1/unmonitor"]);

  await user.click(await screen.findByRole("menuitem", { name: VERB_LABEL.sync }));
  await openMenu(user);
  await user.click(await screen.findByRole("menuitem", { name: ACTION_SEARCH_ALL_MONITORED }));
  await confirm(ACTION_SEARCH_ALL_MONITORED, user);
  expect(posted().slice(2)).toEqual([
    "entity/studio/1/sync-scenes",
    "entity/studio/1/search-all-monitored",
  ]);
});

test("a press Cove refuses for want of a permission names it and offers no Try again", async () => {
  const user = userEvent.setup();
  answers.read = () => monitoringView({ monitored: true });
  answers.job = () => errorAnswer(403, permissionDenial("com.alextomas955.whisparrsync.use"));
  onRoute("GET", "access", {
    canChangeWhisparr: false,
    canConfigure: false,
    canOpenSettings: false,
    canEditVideos: false,
  });
  render(studio(1));

  await pressSync(user);

  await waitFor(() => expect(notices()).toEqual([NEEDS_USE]));
  await user.click(control());
  expect(notices()).toEqual([NEEDS_USE]);
  expect(screen.queryByRole("button", { name: TRY_AGAIN })).toBeNull();
});

test("a press refused for no quality profile keeps its reason after the read back", async () => {
  const user = userEvent.setup();
  answers.change = () => monitoringRefused("noQualityProfile");
  render(studio(1));
  await openMenu(user);

  await user.click(screen.getByRole("menuitem", { name: SCOPE_FUTURE_SCENES }));
  await confirm(SCOPE_FUTURE_SCENES, user);

  // The read that follows answers no refusal, because the read route composes no add.
  await waitFor(() => expect(reads()).toBe(2));
  await answered();
  expect(notices()).toEqual([INSTANCE_OFFERS_NO_QUALITY_PROFILE]);
});

test("a setup reading whose connection check failed is read again until it passes", async () => {
  const newReleasesRow = () =>
    screen.getByRole<HTMLButtonElement>("menuitem", {
      name: (name) => name.startsWith(SCOPE_FUTURE_SCENES),
    });
  vi.useFakeTimers({ shouldAdvanceTime: true });
  const user = userEvent.setup({ advanceTimers: vi.advanceTimersByTime });
  const unreached = setupFailing({ kind: "connection", reason: "unreachable" });
  render(
    withQueryClient(
      <WhisparrStudioActions studio={{ id: 1 }} />,
      createSetupQueryClient(unreached),
    ),
  );
  answerSetup(SETUP_READY);
  await openMenu(user);
  expect(isUnavailable(newReleasesRow())).toBe(true);

  await act(() => vi.advanceTimersByTimeAsync(5_000));

  await waitFor(() => expect(isUnavailable(newReleasesRow())).toBe(false));
  expect(callsTo("GET", "setup")).toHaveLength(1);
});

test("a setup reading whose key was turned down is not read again", async () => {
  vi.useFakeTimers({ shouldAdvanceTime: true });
  const user = userEvent.setup({ advanceTimers: vi.advanceTimersByTime });
  const rejected = setupFailing({ kind: "connection", reason: "keyRejected" });
  render(
    withQueryClient(<WhisparrStudioActions studio={{ id: 1 }} />, createSetupQueryClient(rejected)),
  );
  await openMenu(user);

  await act(() => vi.advanceTimersByTimeAsync(5_000));

  expect(callsTo("GET", "setup")).toHaveLength(0);
});

test.each(PAGES)(
  "a confirmation opened for one %s does not stay open over another",
  async (kind, page) => {
    const user = userEvent.setup();
    answers.read = () => monitoringView({ kind });
    const client = createSetupQueryClient();
    const { rerender } = render(withQueryClient(page(1), client));
    await openMenu(user);
    await user.click(screen.getByRole("menuitem", { name: SCOPE_ALL_SCENES }));
    expect(screen.getByRole("dialog")).toBeTruthy();

    rerender(withQueryClient(page(42), client));

    expect(screen.queryByRole("dialog")).toBeNull();
  },
);

test("an open confirmation stays when a read changes what the control shows", async () => {
  const user = userEvent.setup();
  const client = createSetupQueryClient();
  render(withQueryClient(<WhisparrStudioActions studio={{ id: 1 }} />, client));
  await openMenu(user);
  await user.click(screen.getByRole("menuitem", { name: SCOPE_ALL_SCENES }));

  answers.read = () => monitoringView({ monitored: true, scope: "futureScenes" });
  await act(() =>
    client.invalidateQueries({
      queryKey: whisparrSyncGetMonitoringQueryKey({ path: { kind: "studio", coveId: 1 } }),
    }),
  );

  expect(
    await screen.findByRole("button", { name: "Whisparr: Monitored, new releases" }),
  ).toBeTruthy();
  expect(screen.getByRole("dialog", { name: SCOPE_ALL_SCENES })).toBeTruthy();
});

test("All Scenes asks before it sends over a closed menu, and a cancel sends nothing and returns to the control", async () => {
  const user = userEvent.setup();
  render(studio(42));
  await openMenu(user);

  await user.click(screen.getByRole("menuitem", { name: SCOPE_ALL_SCENES }));

  const dialog = screen.getByRole("dialog", { name: SCOPE_ALL_SCENES });
  expect(screen.queryByRole("menu")).toBeNull();
  expect(await within(dialog).findByText(/^StashDB lists 1,665 scenes/)).toBeTruthy();
  expect(callsTo("POST", "entity/studio/scene-count").map((call) => call.body)).toEqual([
    { entityIds: [42] },
  ]);
  expect(posted()).toEqual([]);

  await user.click(within(dialog).getByRole("button", { name: "Cancel" }));

  expect(screen.queryByRole("dialog")).toBeNull();
  expect(posted()).toEqual([]);
  expect(document.activeElement).toBe(control());
});
