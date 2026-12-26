// @vitest-environment jsdom
import { test, expect, vi, beforeEach, afterEach } from "vitest";
import { act, cleanup, render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { callsTo, errorAnswer, hostCalls, neverAnswers, onRoute } from "../common/lib/testHost";
import { withQueryClient } from "../common/lib/testQueryClient";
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
} from "../common/ui/copy";
import { ACTION_ADD_ALL_MISSING, ACTION_REFLECT_OWNED } from "./monitoringCopy";
import { whisparrSyncGetMonitoringQueryKey } from "../wire";
import {
  answers,
  STARTED,
  answerEntityRoutes,
  studio,
  control,
  MONITOR,
  UNMONITOR,
  answered,
  notices,
  isUnavailable,
  confirm,
  posted,
  reads,
  openMenu,
  pressReflectOwned,
} from "./testMonitorControl";
import { WhisparrPerformerActions, WhisparrStudioActions } from "./EntityMonitorButton";

vi.mock("@cove/runtime/api", () => import("../common/lib/testHost"));

beforeEach(answerEntityRoutes);

afterEach(() => {
  cleanup();
  vi.useRealTimers();
  vi.restoreAllMocks();
});

// The host passes its whole entity object, which carries the library's own identity rows. Asserted
// over everything that left rather than over one forbidden name, so a field nobody thought to
// forbid fails here too.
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

test("choosing a scope posts it, with no identifier of any kind, and reads the state back", async () => {
  const user = userEvent.setup();
  render(studio(42));
  await openMenu(user);

  await user.click(screen.getByRole("menuitem", { name: SCOPE_FUTURE_SCENES }));
  await confirm(SCOPE_FUTURE_SCENES, user);

  const [sent] = callsTo("POST", "entity/studio/42/monitor");
  expect(posted()).toEqual(["entity/studio/42/monitor"]);
  expect(sent.body).toEqual({ scope: "futureScenes" });

  // The mount read, then one more after the action settled: what the entity now is comes from the
  // instance, never from what the browser asked for.
  await waitFor(() => {
    expect(reads()).toBe(2);
  });
});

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
  await waitFor(() => {
    expect(notices()).toEqual(["Whisparr stopped monitoring this studio."]);
  });
});

test("pressing All Scenes again asks and sends it, so a job that stopped can be repeated", async () => {
  const user = userEvent.setup();
  answers.read = () => monitoringView({ monitored: true, scope: "allScenes" });
  render(studio(1));
  await openMenu(user);

  await user.click(screen.getByRole("menuitemradio", { name: SCOPE_ALL_SCENES, checked: true }));
  await confirm(SCOPE_ALL_SCENES, user);

  expect(posted()).toEqual(["entity/studio/1/scope"]);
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

  await user.click(screen.getByRole("menuitem", { name: ACTION_REFLECT_OWNED }));
  await user.click(control());

  const rows = [
    ...screen.getAllByRole("menuitemradio"),
    ...screen.getAllByRole("menuitem").filter((row) => row.tagName === "BUTTON"),
  ];
  expect(rows.every(isUnavailable)).toBe(true);
  await user.click(screen.getByRole("menuitem", { name: (name) => name.startsWith(UNMONITOR) }));

  expect(posted()).toHaveLength(1);
});

test("each verb posts its own route rather than the monitor one", async () => {
  const user = userEvent.setup();
  answers.read = () => monitoringView({ monitored: true });
  render(studio(1));
  await openMenu(user);

  // A scope change on a monitored entity must not share the monitor route: posting that route here
  // would re-add an entity the instance already holds. All Scenes asks for the back catalogue, so it
  // asks before it sends.
  await user.click(screen.getByRole("menuitemradio", { name: SCOPE_ALL_SCENES }));
  await user.click(
    within(screen.getByRole("dialog")).getByRole("button", { name: SCOPE_ALL_SCENES }),
  );
  expect(posted()).toEqual(["entity/studio/1/scope"]);

  await openMenu(user);
  await user.click(await screen.findByRole("menuitem", { name: UNMONITOR }));
  expect(posted()).toEqual(["entity/studio/1/scope", "entity/studio/1/unmonitor"]);
});

test("add all missing is pressed at its own route", async () => {
  const user = userEvent.setup();
  answers.read = () => monitoringView({ monitored: true });
  answers.job = () => STARTED;
  render(studio(1));
  await openMenu(user);

  await user.click(screen.getByRole("menuitem", { name: ACTION_ADD_ALL_MISSING }));

  expect(posted()).toEqual(["entity/studio/1/add-all-missing"]);
});

const NEEDS_CONFIGURE =
  "Your Cove account cannot change Whisparr. It needs permission to configure extensions.";

test("a press Cove refuses for want of a permission names it and offers no Try again", async () => {
  const user = userEvent.setup();
  answers.read = () => monitoringView({ monitored: true });
  answers.job = () => errorAnswer(403, permissionDenial("extensions.configure"));
  onRoute("GET", "access", { canChangeWhisparr: false, canOpenSettings: false });
  render(studio(1));

  await pressReflectOwned(user);

  await waitFor(() => {
    expect(notices()).toEqual([NEEDS_CONFIGURE]);
  });
  await user.click(control());
  expect(notices()).toEqual([NEEDS_CONFIGURE]);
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
  await waitFor(() => {
    expect(reads()).toBe(2);
  });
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
  const unreached = setupFailing({
    kind: "connection",
    subject: null,
    reason: "unreachable",
    agreement: null,
  });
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

  await waitFor(() => {
    expect(isUnavailable(newReleasesRow())).toBe(false);
  });
  expect(callsTo("GET", "setup")).toHaveLength(1);
});

test("a setup reading whose key was turned down is not read again", async () => {
  vi.useFakeTimers({ shouldAdvanceTime: true });
  const user = userEvent.setup({ advanceTimers: vi.advanceTimersByTime });
  const rejected = setupFailing({
    kind: "connection",
    subject: null,
    reason: "keyRejected",
    agreement: null,
  });
  render(
    withQueryClient(<WhisparrStudioActions studio={{ id: 1 }} />, createSetupQueryClient(rejected)),
  );
  await openMenu(user);

  await act(() => vi.advanceTimersByTimeAsync(5_000));

  expect(callsTo("GET", "setup")).toHaveLength(0);
});

// Cove mounts its studio and performer pages under a key with the id.
const PAGES = [
  ["studio", (id: number) => <WhisparrStudioActions key={id} studio={{ id }} />],
  ["performer", (id: number) => <WhisparrPerformerActions key={id} performer={{ id }} />],
] as const;

test.each(PAGES)(
  "a confirmation opened for one %s does not stay open over another",
  async (kind, page) => {
    const user = userEvent.setup();
    answers.read = () => monitoringView({ kind });
    const client = createSetupQueryClient();
    const { rerender } = render(withQueryClient(page(1), client));
    await openMenu(user);
    await user.click(
      screen.getByRole("menuitem", { name: kind === "studio" ? SCOPE_ALL_SCENES : MONITOR }),
    );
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

// A performer has no narrower scope, so its confirmation names no way back to one.
test("a performer's Monitor asks before it sends and says nothing about narrowing a scope", async () => {
  const user = userEvent.setup();
  answers.read = () => monitoringView({ kind: "performer" });
  render(
    withQueryClient(<WhisparrPerformerActions performer={{ id: 7 }} />, createSetupQueryClient()),
  );
  await openMenu(user);

  await user.click(screen.getByRole("menuitem", { name: MONITOR }));

  const dialog = screen.getByRole("dialog", { name: MONITOR });
  expect(
    within(dialog).getByText(
      "New and older scenes that you do not have download when your indexers offer them. Scenes on Whisparr's exclusion list stay excluded.",
    ),
  ).toBeTruthy();
  expect(posted()).toEqual([]);
});

test("All Scenes asks before it sends over a closed menu, and a cancel sends nothing and returns to the control", async () => {
  const user = userEvent.setup();
  render(studio(42));
  await openMenu(user);

  await user.click(screen.getByRole("menuitem", { name: SCOPE_ALL_SCENES }));

  const dialog = screen.getByRole("dialog", { name: SCOPE_ALL_SCENES });
  expect(screen.queryByRole("menu")).toBeNull();
  expect(
    within(dialog).getByText(
      "New and older scenes that you do not have download when your indexers offer them. Scenes on Whisparr's exclusion list stay excluded. Monitor new releases does not stop the older ones.",
    ),
  ).toBeTruthy();
  expect(posted()).toEqual([]);

  await user.click(within(dialog).getByRole("button", { name: "Cancel" }));

  expect(screen.queryByRole("dialog")).toBeNull();
  expect(posted()).toEqual([]);
  expect(document.activeElement).toBe(control());
});

test("standing by All Scenes posts the scope the row carries", async () => {
  const user = userEvent.setup();
  render(studio(42));
  await openMenu(user);

  await user.click(screen.getByRole("menuitem", { name: SCOPE_ALL_SCENES }));
  await user.click(
    within(screen.getByRole("dialog")).getByRole("button", { name: SCOPE_ALL_SCENES }),
  );

  expect(callsTo("POST", "entity/studio/42/monitor").map((call) => call.body)).toEqual([
    { scope: "allScenes" },
  ]);
  expect(screen.queryByRole("dialog")).toBeNull();
  expect(screen.queryByRole("menu")).toBeNull();
});

// Each starts downloads or cannot be undone from Cove, so a single studio asks first, as a
// selection does.
test.each([
  [
    SCOPE_FUTURE_SCENES,
    "New scenes download when your indexers offer them. Older scenes that Whisparr does not have go on its exclusion list, and Monitor all scenes does not remove them. Older scenes that it already monitors can still download.",
  ],
  [
    "Search all monitored",
    "Whisparr searches for every scene it monitors for this studio and downloads what it finds. That can include better files for scenes you have.",
  ],
])("%s asks before it sends, and a cancel sends nothing", async (label, message) => {
  const user = userEvent.setup();
  answers.read = () => monitoringView({ monitored: true, scope: "allScenes" });
  render(studio(42));
  await openMenu(user);

  await user.click(
    screen.getByRole(label === SCOPE_FUTURE_SCENES ? "menuitemradio" : "menuitem", { name: label }),
  );

  const dialog = screen.getByRole("dialog", { name: label });
  expect(dialog.textContent).toContain(message);
  await user.click(within(dialog).getByRole("button", { name: "Cancel" }));

  expect(screen.queryByRole("dialog")).toBeNull();
  expect(posted()).toEqual([]);
});
