// @vitest-environment jsdom
import { test, expect, vi, beforeEach, afterEach } from "vitest";
import { act, render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { callsTo, errorAnswer, hostCalls, onRoute } from "../common/lib/testHost";
import { withQueryClient } from "@cove-extensions/ui-shared/testQueryClient";
import {
  jobStatus,
  missingPage,
  monitoringRefused,
  monitoringView,
} from "../common/lib/testAnswers";
import { createSetupQueryClient } from "../common/lib/testSetup";
import { RUN_IS_RUNNING, SCOPE_ALL_SCENES, SCOPE_FUTURE_SCENES } from "../common/ui/copy";
import {
  ACTION_LINK_MY_FILES,
  WHISPARR_IN_WHISPARR_NOT_MONITORED,
  WHISPARR_MONITORED,
} from "./monitoringCopy";
import {
  whisparrSyncGetMissingPageQueryKey,
  whisparrSyncGetMonitoringQueryKey,
  type AddMyScenesEnqueued,
  type BulkJobStatus,
} from "../wire";
import {
  answers,
  STARTED,
  DECLINED,
  answerEntityRoutes,
  studio,
  control,
  UNMONITOR,
  NOT_FINISHED,
  REFUSED,
  glyphs,
  answered,
  notices,
  confirm,
  reads,
  openMenu,
  pressLinkFiles,
  PAGES,
} from "./testMonitorControl";
import { WhisparrPerformerActions, WhisparrStudioActions } from "./EntityMonitorButton";

// The status of a run that goes on is read again after a wait that grows.
const RUN_BUDGET = { timeout: 3000 };

beforeEach(answerEntityRoutes);

afterEach(() => {
  vi.restoreAllMocks();
});

test.each([
  [
    "studio",
    () => withQueryClient(<WhisparrStudioActions studio={{ id: 42 }} />, createSetupQueryClient()),
    "entity/studio/42/monitoring",
  ],
  [
    "performer",
    () =>
      withQueryClient(<WhisparrPerformerActions performer={{ id: 7 }} />, createSetupQueryClient()),
    "entity/performer/7/monitoring",
  ],
])("the %s control reads the mounted entity's monitoring once", async (_kind, node, route) => {
  answers.read = () => monitoringView({ kind: _kind === "studio" ? "studio" : "performer" });

  render(node());
  await answered();

  expect(hostCalls.map((call) => `${call.method} ${call.route}`)).toEqual([`GET ${route}`]);
});

// The change can reach Whisparr although its answer never reaches the browser.
test("a press that got no answer has the state read again, and states no failure over the state it asked for", async () => {
  const user = userEvent.setup();
  answers.read = () => monitoringView({ monitored: true, scope: "allScenes" });
  render(studio(1));
  await openMenu(user);
  answers.change = () => {
    answers.read = () => monitoringView();
    return Promise.reject(new Error("the connection dropped"));
  };

  await user.click(screen.getByRole("menuitem", { name: UNMONITOR }));

  await screen.findByRole("menuitem", { name: SCOPE_ALL_SCENES });
  await answered();
  expect(notices()).toEqual([]);
});

// The state was there before the press, so it does not show that the job was started again.
test("a second press on All Scenes that got no answer states the failure", async () => {
  const user = userEvent.setup();
  answers.read = () => monitoringView({ monitored: true, scope: "allScenes" });
  answers.change = () => Promise.reject(new Error("the connection dropped"));
  render(studio(1));
  await openMenu(user);

  await user.click(screen.getByRole("menuitemradio", { name: SCOPE_ALL_SCENES, checked: true }));
  await confirm(SCOPE_ALL_SCENES, user);

  await waitFor(() => expect(reads()).toBe(2));
  await answered();
  expect(notices()).toEqual([NOT_FINISHED]);
});

test("a run whose status cannot be read any more says so and has the entity read again", async () => {
  const user = userEvent.setup();
  answers.read = () => monitoringView({ monitored: true });
  answers.job = () => STARTED;
  const gone = Promise.withResolvers<ReturnType<typeof errorAnswer>>();
  onRoute("GET", "job-status/job-1", () => gone.promise);
  render(studio(1));

  await pressLinkFiles(user);
  await screen.findByText(/^The job is running\./);
  gone.resolve(errorAnswer(404));

  await waitFor(() => expect(reads()).toBe(3));
  expect(callsTo("GET", "job-status/job-1")).toHaveLength(1);
  expect(notices()).toEqual([
    "Cove could not read the job's result. Check Settings → Operations → Jobs.",
  ]);
});

test("a read that did not reach Whisparr is asked again until Whisparr answers", async () => {
  vi.useFakeTimers({ shouldAdvanceTime: true });
  answers.read = () => monitoringRefused("didNotReachWhisparr");
  render(studio(1));
  await screen.findByRole("button", {
    name: (name) => name.startsWith("Whisparr: Unknown"),
  });

  answers.read = () => monitoringView();
  await act(() => vi.advanceTimersByTimeAsync(5_000));

  expect(
    await screen.findByRole("button", { name: WHISPARR_IN_WHISPARR_NOT_MONITORED }),
  ).toBeTruthy();
  expect(reads()).toBe(2);
});

test("a read that keeps not reaching Whisparr is asked a bounded number of times, then left", async () => {
  vi.useFakeTimers({ shouldAdvanceTime: true });
  answers.read = () => monitoringRefused("didNotReachWhisparr");
  render(studio(1));
  await screen.findByRole("button", {
    name: (name) => name.startsWith("Whisparr: Unknown"),
  });

  for (const [wait, expectedReads] of [
    [4_900, 1],
    [200, 2],
    [10_000, 3],
    [20_000, 4],
    [40_000, 5],
    [60_000, 6],
  ] as const) {
    await act(() => vi.advanceTimersByTimeAsync(wait));
    await waitFor(() => expect(reads()).toBe(expectedReads));
  }

  await act(() => vi.advanceTimersByTimeAsync(7 * 60_000));
  await waitFor(() => expect(reads()).toBe(13));
  await act(() => vi.advanceTimersByTimeAsync(30 * 60_000));
  expect(reads()).toBe(13);
});

test("a read back that fails keeps the state it had on screen", async () => {
  const user = userEvent.setup();
  answers.read = () => monitoringView({ monitored: true });
  answers.job = () => STARTED;
  onRoute("GET", "job-status/job-1", jobStatus("running"));
  render(studio(1));
  await openMenu(user);

  answers.read = () => Promise.reject(new Error("nothing answered"));
  await user.click(screen.getByRole("menuitem", { name: ACTION_LINK_MY_FILES }));
  // The read back, and the one retry Cove's client makes of a failed read.
  await waitFor(() => expect(reads()).toBe(3));
  await answered();

  expect(control().getAttribute("aria-label")).toBe(WHISPARR_MONITORED);
  expect(glyphs()).toBe(2);
});

test.each(PAGES)(
  "a press for one %s states nothing on another, and its answer has the first one read again",
  async (kind, page) => {
    const user = userEvent.setup();
    const answer = Promise.withResolvers<AddMyScenesEnqueued>();
    answers.job = () => answer.promise;
    answers.read = () => monitoringView({ kind, monitored: true });
    const client = createSetupQueryClient();
    const { rerender } = render(withQueryClient(page(1), client));

    await pressLinkFiles(user);
    rerender(withQueryClient(page(42), client));

    await waitFor(() => expect(callsTo("GET", `entity/${kind}/42/monitoring`)).toHaveLength(1));
    await answered();

    answer.resolve(DECLINED);
    await waitFor(() =>
      expect(
        client.getQueryState(whisparrSyncGetMonitoringQueryKey({ path: { kind, coveId: 1 } }))
          ?.isInvalidated,
      ).toBe(true),
    );

    expect(notices()).toEqual([]);
    expect(callsTo("GET", `entity/${kind}/42/monitoring`)).toHaveLength(1);
  },
);

test("an action that was carried out has the Missing tab of that entity alone read again", async () => {
  const user = userEvent.setup();
  answers.read = () => monitoringView({ monitored: true });
  answers.job = () => STARTED;
  const client = createSetupQueryClient();
  const thisPage = whisparrSyncGetMissingPageQueryKey({
    path: { kind: "studio", coveId: 1 },
    query: { page: 1 },
  });
  const otherPage = whisparrSyncGetMissingPageQueryKey({
    path: { kind: "studio", coveId: 42 },
    query: { page: 1 },
  });
  client.setQueryData(thisPage, missingPage());
  client.setQueryData(otherPage, missingPage());
  render(withQueryClient(<WhisparrStudioActions studio={{ id: 1 }} />, client));

  await pressLinkFiles(user);

  await waitFor(() => expect(client.getQueryState(thisPage)?.isInvalidated).toBe(true));
  expect(client.getQueryState(otherPage)?.isInvalidated).toBe(false);
});

// The follow of a run outlasts the control that started it, so another test's job is still read
// here.
test("a run that ends after its page closed has the entity and its Missing tab read again", async () => {
  const user = userEvent.setup();
  answers.read = () => monitoringView({ monitored: true });
  answers.job = () => ({ ...STARTED, jobId: "job-of-a-closed-page" });
  const ended = Promise.withResolvers<BulkJobStatus>();
  onRoute("GET", "job-status/job-of-a-closed-page", () => ended.promise);
  const client = createSetupQueryClient();
  const monitoring = whisparrSyncGetMonitoringQueryKey({ path: { kind: "studio", coveId: 1 } });
  const missing = whisparrSyncGetMissingPageQueryKey({
    path: { kind: "studio", coveId: 1 },
    query: { page: 1 },
  });
  const { unmount } = render(withQueryClient(<WhisparrStudioActions studio={{ id: 1 }} />, client));
  await pressLinkFiles(user);
  await waitFor(() => expect(callsTo("GET", "job-status/job-of-a-closed-page")).toHaveLength(1));
  await answered();

  unmount();
  client.setQueryData(monitoring, monitoringView({ monitored: true }));
  client.setQueryData(missing, missingPage());
  ended.resolve(jobStatus("completed"));

  await waitFor(() => expect(client.getQueryState(monitoring)?.isInvalidated).toBe(true));
  expect(client.getQueryState(missing)?.isInvalidated).toBe(true);
});

test("a page opened again shows the job it left, and then its result until the page closes", async () => {
  const user = userEvent.setup();
  const ran = "3 linked, 0 refused by Whisparr.";
  answers.read = () => monitoringView({ monitored: true });
  answers.job = () => ({ ...STARTED, jobId: "job-of-a-page-left" });
  onRoute("GET", "job-status/job-of-a-page-left", jobStatus("running"));
  const client = createSetupQueryClient();
  const open = () =>
    render(withQueryClient(<WhisparrStudioActions studio={{ id: 1 }} />, client)).unmount;
  const leave = open();
  await pressLinkFiles(user);
  await waitFor(() => expect(notices()).toEqual([RUN_IS_RUNNING]));

  leave();
  const leaveAgain = open();
  expect(notices()).toEqual([RUN_IS_RUNNING]);
  onRoute("GET", "job-status/job-of-a-page-left", jobStatus("completed", { summary: ran }));
  await waitFor(() => expect(notices()).toEqual([ran]), RUN_BUDGET);

  leaveAgain();
  open();
  await answered();
  expect(notices()).toEqual([]);
});

test("a performer reads as unmonitored until the job that lists its older scenes ends", async () => {
  const user = userEvent.setup();
  answers.read = () => monitoringView({ kind: "performer" });
  answers.change = () => monitoringView({ kind: "performer", jobId: "job-of-new-releases" });
  onRoute("GET", "job-status/job-of-new-releases", jobStatus("running"));
  render(
    withQueryClient(<WhisparrPerformerActions performer={{ id: 1 }} />, createSetupQueryClient()),
  );
  await openMenu(user);

  await user.click(screen.getByRole("menuitem", { name: SCOPE_FUTURE_SCENES }));
  await confirm(SCOPE_FUTURE_SCENES, user);

  expect(callsTo("POST", "entity/performer/1/monitor").map((sent) => sent.body)).toEqual([
    { scope: "futureScenes" },
  ]);
  await waitFor(() =>
    expect(notices()).toEqual([
      "Whisparr reads the scenes of this performer first. New releases are monitored after that. The result will be in Settings → Operations → Jobs.",
    ]),
  );
  await answered();
  expect(control().getAttribute("aria-label")).toBe(WHISPARR_IN_WHISPARR_NOT_MONITORED);

  answers.read = () =>
    monitoringView({ kind: "performer", monitored: true, scope: "futureScenes" });
  onRoute(
    "GET",
    "job-status/job-of-new-releases",
    jobStatus("completed", { summary: "Monitored: new releases." }),
  );

  await waitFor(() => expect(notices()).toEqual(["Monitored: new releases."]), RUN_BUDGET);
  await waitFor(() =>
    expect(control().getAttribute("aria-label")).toBe("Whisparr: Monitored, new releases"),
  );
});

test("Unmonitor is offered while a job will monitor a performer's new releases, and withdraws that", async () => {
  const user = userEvent.setup();
  answers.read = () => monitoringView({ kind: "performer" });
  answers.change = () => monitoringView({ kind: "performer", jobId: "job-to-withdraw" });
  onRoute("GET", "job-status/job-to-withdraw", jobStatus("pending"));
  const client = createSetupQueryClient();
  const open = () =>
    render(withQueryClient(<WhisparrPerformerActions performer={{ id: 1 }} />, client)).unmount;
  const leave = open();
  await openMenu(user);
  expect(screen.queryByRole("menuitem", { name: UNMONITOR })).toBeNull();
  await user.click(screen.getByRole("menuitem", { name: SCOPE_FUTURE_SCENES }));
  await confirm(SCOPE_FUTURE_SCENES, user);
  await openMenu(user);

  answers.change = () => monitoringView({ kind: "performer", present: false });
  await user.click(await screen.findByRole("menuitem", { name: UNMONITOR }));

  await waitFor(() =>
    expect(notices()).toEqual([
      "New releases will not be monitored. This performer stays unmonitored.",
    ]),
  );
  expect(callsTo("POST", "entity/performer/1/unmonitor")).toHaveLength(1);
  await answered();
  expect(screen.queryByRole("menuitem", { name: UNMONITOR })).toBeNull();

  leave();
  open();
  await openMenu(user);
  expect(notices()).toEqual([]);
  expect(screen.queryByRole("menuitem", { name: UNMONITOR })).toBeNull();
});

test("a refused Unmonitor leaves the job that will monitor new releases on the page", async () => {
  const user = userEvent.setup();
  answers.read = () => monitoringView({ kind: "performer" });
  answers.change = () => monitoringView({ kind: "performer", jobId: "job-that-stays" });
  onRoute("GET", "job-status/job-that-stays", jobStatus("running"));
  render(
    withQueryClient(<WhisparrPerformerActions performer={{ id: 1 }} />, createSetupQueryClient()),
  );
  await openMenu(user);
  await user.click(screen.getByRole("menuitem", { name: SCOPE_FUTURE_SCENES }));
  await confirm(SCOPE_FUTURE_SCENES, user);
  await openMenu(user);

  answers.change = () => monitoringRefused("instanceRefused");
  await user.click(await screen.findByRole("menuitem", { name: UNMONITOR }));

  await waitFor(() => expect(notices()).toEqual([REFUSED]));
  expect(screen.getByRole("menuitem", { name: UNMONITOR })).toBeTruthy();
});
